using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

// Where the player is and how they get around, and the one list that all their stations are in.
public sealed partial class MainViewModel
{
    private readonly Stack<Page> _history = new();

    public Toasts Toasts { get; } = new();

    public bool OnEditor => Page == Page.Editor;

    /// <summary>The editor belongs to the stations: the side bar marks Stations for both.</summary>
    public bool InStations => OnStations || OnEditor;

    public bool CanGoBack => _history.Count > 0;

    /// <summary>Set while files are dragged over the window, so that it can show where they may be dropped.</summary>
    [ObservableProperty] private bool _isDragging;

    /// <summary>What dropping the files would do, on the page that is open.</summary>
    public string DragText => OnEditor ? "Drop sounds or a picture" : "Drop station files to add them";

    /// <summary>Windows lets no ordinary program, such as Explorer, drop files on one that runs as administrator.</summary>
    public static bool CannotDrop => Environment.IsPrivilegedProcess;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task GoTo(Page page) => Show(page, remember: true);

    /// <returns>False when the player chose to stay, in a station with changes that are not saved.</returns>
    private async Task<bool> Show(Page page, bool remember)
    {
        if (page == Page.Editor && Maker.Station == null) page = Page.Stations;
        if (page == Page) return true;
        // Going to the list closes the station. With nothing to ask this goes on at once.
        if (page == Page.Stations && !await Maker.MayClose()) return false;
        if (page == Page) return true;
        if (page != Page.Editor) Maker.Station?.StopPlaying();
        StationEditor? left = page == Page.Stations ? Maker.Station : null;
        if (remember) _history.Push(Page);
        Toasts.CloseCommand.Execute(null);      // what it offers to take back belongs to the page that is left
        Page = page;
        if (left != null) Leave(left);
        OnPropertyChanged(nameof(CanGoBack));
        return true;
    }

    /// <summary>Closes the station that was being edited. Its changes are saved, but a change is in the game only once the station is built.</summary>
    private void Leave(StationEditor station)
    {
        (string name, string folder, bool tell) = (station.Heading, station.Folder, station.HasUnbuiltChanges && station.IsReady);
        Maker.CloseStation();
        if (tell) Toasts.Show($"{name}: saved, not built yet", "Open", () => _ = Maker.OpenStation(folder));
    }

    /// <summary>Goes to where the player was before. A station that was closed since is skipped.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Back()
    {
        while (_history.TryPop(out Page page))
        {
            if (page == Page || page == Page.Editor && Maker.Station == null) continue;
            if (!await Show(page, remember: false)) _history.Push(page);       // stayed: the way back is still there
            break;
        }
        OnPropertyChanged(nameof(CanGoBack));
    }

    /// <summary>From a station to the list it is in.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Up() => GoTo(Page.Stations);

    private void StationOpened()
    {
        if (Maker.Station != null) _ = Show(Page.Editor, remember: true);
        else if (OnEditor) _ = Show(Page.Stations, remember: false);
    }

    // The list: stations in the stations folder and in the game, then those that are only being made.

    /// <summary>Stations that are being made and were never put in the stations folder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(IsEmpty))]
    private IReadOnlyList<StationRow> _drafts = [];

    public IReadOnlyList<StationRow> Rows => [.. Stations, .. Drafts];

    /// <summary>Whether there is nothing at all to show yet.</summary>
    public bool IsEmpty => HasNoStations && Drafts.Count == 0;

    partial void OnStationsChanged(IReadOnlyList<StationRow> value)
    {
        IReadOnlyList<StationRow> before = Drafts;
        ListDrafts();
        if (!ReferenceEquals(before, Drafts)) return;      // the new drafts have told the list already
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void ListDrafts()
    {
        // A folder is no draft when the station made from it is in the list: that station opens it.
        bool Listed(ProjectRow p) => Stations.Any(s => s.Pack is { } pack && pack.Id == p.Id && (p.CopyOf == null ? pack.EditOf == null : p.CopyOf == (pack.EditOf ?? pack.ContentHash)));
        List<StationRow> drafts = Maker.Projects.Where(p => !Listed(p)).Select(p => new StationRow(p, RemoveDraft, _platform.Show)).ToList();
        if (!StationRow.Same(drafts, Drafts)) Drafts = drafts;
    }

    private async Task RemoveDraft(StationRow row)
    {
        if (IsBusy || Dialog.IsOpen || row.Folder is not { } folder) return;
        bool own = Maker.Owns(folder);
        string what = own ? "Its folder goes to the Recycle Bin, with the sounds in it." : "ACROL forgets this folder. The folder itself stays where it is.";
        if (await Dialog.Ask($"Remove {row.Name}?", what, "Remove", danger: own)) Maker.Remove(folder);
    }

    // Setup.

    public string SetupProgress => Checks.Count == 0 ? "" : $"{Checks.Count(c => c.IsOk)} of {Checks.Count} ready";
    public string SetupLeft => Checks.Count(c => !c.IsOk) is var left && left == 1 ? "Setup has 1 step left." : $"Setup has {left} steps left.";

    partial void OnChecksChanged(IReadOnlyList<CheckRow> value)
    {
        OnPropertyChanged(nameof(SetupProgress));
        OnPropertyChanged(nameof(SetupLeft));
    }

    /// <summary>The first sentence of the game's warning, for where there is room for no more.</summary>
    public string? WarningShort => Warning?.Split('.')[0];

    // Settings.

    public IReadOnlyList<string> Themes { get; } = ["Same as Windows", "Light", "Dark"];

    public int Theme
    {
        get => _settings.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
        set
        {
            string? theme = value switch { 1 => "light", 2 => "dark", _ => null };
            if (theme == _settings.Theme) return;
            _settings.Theme = theme;
            _settings.Save();
            _platform.SetTheme(theme);
            OnPropertyChanged();
        }
    }

    /// <summary>Whether a station being made is saved at every change. Without it the station has a Save button.</summary>
    public bool AutoSave
    {
        get => _settings.AutoSave;
        set
        {
            if (value == _settings.AutoSave) return;
            _settings.AutoSave = value;
            _settings.Save();
            Maker.Station?.AutoSaveChanged();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<string> Accents { get; } = ["Same as Windows", .. Design.Accents.Choices.Select(c => c.Name)];

    public int Accent
    {
        get => Design.Accents.Choices.Select(c => c.Key).ToList().IndexOf(_settings.Accent ?? "") + 1;      // 0 when it is none of them
        set
        {
            string? accent = value >= 1 && value <= Design.Accents.Choices.Count ? Design.Accents.Choices[value - 1].Key : null;
            if (accent == _settings.Accent) return;
            _settings.Accent = accent;
            _settings.Save();
            _platform.SetAccent(accent);
            OnPropertyChanged();
        }
    }
}
