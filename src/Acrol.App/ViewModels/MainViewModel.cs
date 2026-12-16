using System.Reflection;
using System.Text;
using Acrol.App.Backends;
using Acrol.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

public enum Page { Stations, Maker, Setup, Settings }

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IReadOnlyList<IBackend> _backends;
    private readonly AppSettings _settings;
    private readonly IPlatform _platform;
    private const string Project = "https://github.com/acrol-project/";
    private readonly StringBuilder _log = new();
    private IBackend? _backend;
    private Dictionary<string, (DateTime Changed, PackInfo? Pack)> _packs = [];
    private bool _started;

    /// <param name="projects">Where stations being made are kept.</param>
    public MainViewModel(IReadOnlyList<IBackend> backends, AppSettings settings, IPlatform platform, string projects)
    {
        (_backends, _settings, _platform) = (backends, settings, platform);
        _backend = backends.FirstOrDefault(b => b.Name == settings.Backend) ?? backends.FirstOrDefault();
        Games = backends.Select(b => b.Name).ToList();
        Maker = new MakerViewModel(platform, Dialog, settings, projects, AddBuilt);
    }

    public Dialog Dialog { get; } = new();
    public MakerViewModel Maker { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnStations), nameof(OnMaker), nameof(OnSetup), nameof(OnSettings))]
    private Page _page;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameName), nameof(Warning), nameof(GameFolder), nameof(StationsFolder), nameof(IsInstalled), nameof(CanUpdate), nameof(UpdateText), nameof(Summary), nameof(Problem), nameof(HasNoStations))]
    private StatusReport? _report;

    [ObservableProperty] private IReadOnlyList<StationRow> _stations = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SetupIncomplete))]
    private IReadOnlyList<CheckRow> _checks = [];

    /// <summary>Why nothing can be shown, or null.</summary>
    [ObservableProperty] private string? _failure;

    /// <summary>Set while the game is being changed. The window must not close then.</summary>
    [ObservableProperty] private bool _isChangingGame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    public bool IsIdle => !IsBusy;
    public bool OnStations => Page == Page.Stations;
    public bool OnMaker => Page == Page.Maker;
    public bool OnSetup => Page == Page.Setup;
    public bool OnSettings => Page == Page.Settings;

    public string GameName => Report?.GameName ?? "";
    public string? Warning => Report?.Warning;
    public string? GameFolder => Report?.GameFolder;
    public string StationsFolder => Report?.StationsFolder ?? "";
    public bool IsInstalled => Report?.Installed == true;
    public bool HasNoStations => Report != null && Report.Stations.Count == 0 && Report.BrokenPacks.Count == 0;

    /// <summary>Whether the setup page has something left to do.</summary>
    public bool SetupIncomplete => Checks.Any(c => !c.IsOk);

    public string? Problem => Report?.Problems.FirstOrDefault()?.Message;

    /// <summary>The player removed their last station: then there is nothing to sync, only to take out.</summary>
    private bool OnlyUninstall => Report is { Installed: true, BrokenPacks.Count: 0 } r && r.Stations.All(s => s.File == null);

    public bool CanUpdate => Report is { GameFolder: not null, BrokenPacks.Count: 0 } r && (r.NeedsSync && r.Stations.Count > 0 || OnlyUninstall);
    public string UpdateText => OnlyUninstall ? "Take ACROL out of the game" : "Update game";

    public string Summary
    {
        get
        {
            if (Report is not { } r) return "";
            if (r.GameFolder == null) return "The game was not found. See Setup.";
            if (r.BrokenPacks.Count > 0) return "Remove the packs that cannot be used first.";
            if (OnlyUninstall) return "You have no stations left.";
            if (r.Stations.Count == 0) return "";
            if (!r.NeedsSync) return "Everything is up to date.";
            static string N(int n) => n == 1 ? "1 station" : $"{n} stations";
            int put = r.Stations.Count(s => s.State is "new" or "changed" or "unknown"), remove = r.Stations.Count(s => s.State == "removed");
            string what = (put, remove) switch
            {
                (0, 0) => "The game needs an update.",
                (_, 0) => $"{N(put)} to put in the game.",
                (0, _) => $"{N(remove)} to take out of the game.",
                _ => $"{N(put)} to put in the game, {N(remove)} to take out."
            };
            return what + " You will see every change first.";
        }
    }

    public static string VersionText => "ACROL app " + typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    public string Log => _log.ToString();
    public bool HasLog => _log.Length > 0;

    private Dictionary<string, string> Options => _settings.For(_backend!.Name);

    [RelayCommand]
    private void GoTo(Page page)
    {
        if (page != Page.Maker) Maker.Station?.StopPlaying();
        Page = page;
    }

    /// <summary>Reads the state of the game and the stations folder again.</summary>
    [RelayCommand]
    public async Task Refresh()
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await Read(); }
        finally { IsBusy = false; }
    }

    private async Task Read()
    {
        if (_backend == null)
        {
            Failure = "No game tool was found next to the app. Unzip the whole download again, and start the app from there.";
            return;
        }
        try
        {
            StatusReport report = await _backend.Status(Options);
            _packs = await Task.Run(() => ReadPacks(report));
            Stations = [.. report.BrokenPacks.Select(p => new StationRow(p, Remove)), .. report.Stations.Select(s => new StationRow(s, s.File == null ? null : _packs[s.File].Pack, Remove))];
            Report = report;
            Checks = report.Checks.Select(Row).ToList();
            Failure = null;
        }
        catch (BackendException e)
        {
            (Report, Stations, Checks, Failure) = (null, [], [], e.Message);
        }
        if (!_started && Report != null)
        {
            _started = true;
            if (SetupIncomplete) Page = Page.Setup;
        }
    }

    /// <summary>Reads only the packs that changed since the last time.</summary>
    private Dictionary<string, (DateTime, PackInfo?)> ReadPacks(StatusReport report)
    {
        var result = new Dictionary<string, (DateTime, PackInfo?)>();
        foreach (string file in report.Stations.Select(s => s.File).OfType<string>())
        {
            DateTime changed = File.GetLastWriteTimeUtc(file);
            result[file] = _packs.TryGetValue(file, out var known) && known.Changed == changed ? known : (changed, StationFolder.Read(file).Pack);
        }
        return result;
    }

    private CheckRow Row(SetupCheck check)
    {
        string key = $"{_backend!.Name}/{check.Code}";
        return new CheckRow(check, _settings.Ticked.Contains(key), ticked =>
        {
            if (ticked) _settings.Ticked.Add(key);
            else _settings.Ticked.Remove(key);
            _settings.Save();
            Checks = Report!.Checks.Select(Row).ToList();
        }, () => Choose(check.Choose!), _platform.OpenUrl);
    }

    private async Task Choose(SetupOption option)
    {
        string? chosen = option.File == null ? await _platform.PickFolder(option.Label) : await _platform.PickFile(option.Label, option.File);
        if (chosen != null) await SetOption(option.Option, chosen);
    }

    private async Task SetOption(string option, string value)
    {
        Options[option] = value;
        _settings.Save();
        await Refresh();
    }

    [RelayCommand]
    private async Task AddStation() => await Add(await _platform.PickPacks());

    /// <summary>Takes what was dropped on the window: finished stations anywhere, the rest only where stations are made.</summary>
    public async Task Drop(IReadOnlyList<string> files)
    {
        if (Dialog.IsOpen) return;
        bool station = files.Any(f => File.Exists(Path.Combine(f, AcrolInfo.ManifestFileName)));
        if (station) GoTo(Page.Maker);
        if (station || OnMaker && !files.All(f => f.EndsWith(AcrolInfo.PackExtension, StringComparison.OrdinalIgnoreCase))) await Maker.Drop(files);
        else await Add(files);
    }

    private async Task AddBuilt(string file)
    {
        if (Report == null) await Dialog.Tell("The station was not added", "The app could not find out where your stations are. The Stations page says why. The finished file stays where it is.");
        else await Add([file], replace: true);
    }

    /// <summary>Puts packs into the stations folder. The game stays as it is until it is updated.</summary>
    /// <param name="replace">Whether an earlier version is replaced without a question.</param>
    public async Task Add(IReadOnlyList<string> files, bool replace = false)
    {
        if (Report == null || IsBusy || Dialog.IsOpen) return;
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            (PackInfo? pack, string? problem) = await Task.Run(() => StationFolder.Read(file));
            if (pack == null)
            {
                await Dialog.Tell($"{name} cannot be added", problem!);
                continue;
            }
            StationStatus? known = Report.Stations.FirstOrDefault(s => s.Id == pack.Id && s.File != null);
            if (known != null && !replace && !await Dialog.Ask($"Replace {known.Name}?", "You already have this station. The new file takes the place of the old one.", "Replace")) continue;
            string folder = StationsFolder;
            try { await Task.Run(() => StationFolder.Add(file, folder, known?.File)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Dialog.Tell($"{name} cannot be added", e.Message); }
            await Refresh();
            if (Report == null) return;
        }
        if (files.Count > 0) GoTo(Page.Stations);
    }

    private async Task Remove(StationRow row)
    {
        if (IsBusy || Dialog.IsOpen) return;
        string after = row.State is "new" or "broken" ? "" : " It stays in the game until you update the game.";
        if (!await Dialog.Ask($"Remove {row.Name}?", "Its file goes to the Recycle Bin." + after, "Remove")) return;
        try { _platform.MoveToRecycleBin(row.File!); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { await Dialog.Tell("The file was not removed", e.Message); }
        await Refresh();
    }

    [RelayCommand]
    private Task Update() => OnlyUninstall ? Uninstall()
        : Change("sync", "Updating the game", "Update the game?", "Update game", "The game is up to date", "Start it in Story Mode to hear your stations.");

    [RelayCommand]
    private Task Uninstall() =>
        Change("uninstall", "Taking ACROL out of the game", "Take ACROL out of the game?", "Take out", "ACROL is out of the game", "Your station files were not touched.");

    private async Task Change(string command, string waiting, string question, string yes, string done, string doneText)
    {
        if (IsBusy || Dialog.IsOpen || _backend == null) return;
        IsBusy = true;
        _log.Clear();
        string? title = null, text = null;
        try
        {
            var options = new Dictionary<string, string>(Options);
            if (command == "sync" && Report?.Problems.FirstOrDefault(p => p.SyncOption != null)?.SyncOption is { } option) options[option] = "";
            Dialog.Wait(waiting, "Looking at the game", 0);
            bool changed = await _backend.Run(command, options, async q =>
            {
                string intro = (command == "sync" ? "This will be written." : "This will be removed.") + " The game's own files are not touched.";
                bool go = await Dialog.Ask(question, intro, yes, "Cancel", q.Changes, q.Warnings);
                IsChangingGame = go;
                if (go) Dialog.Wait(waiting, "Starting", 0);
                return go;
            }, step => Dialog.Wait(waiting, step.Text, 100.0 * step.Done / Math.Max(1, step.Total)), line => _log.AppendLine(line));
            if (changed) (title, text) = (done, doneText);
        }
        catch (BackendException e)
        {
            _log.AppendLine(e.Message);
            (title, text) = ("That did not work", Explain(e));
        }
        finally
        {
            IsChangingGame = false;
            Dialog.Close();
            IsBusy = false;
        }
        OnPropertyChanged(nameof(Log));
        OnPropertyChanged(nameof(HasLog));
        await Refresh();
        if (title != null) await Dialog.Tell(title, text!);
    }

    /// <summary>Backends explain problems in terms of their own options. Here the player has buttons instead.</summary>
    private static string Explain(BackendException e) => e.Code switch
    {
        "game-running" => "The game is running. Close it, then try again.",
        "tool-missing" => "A program that ACROL needs is missing. See Setup.",
        "game-not-found" => "The game was not found. See Setup.",
        "access-denied" => "Windows does not let ACROL write there. Close the app, right-click it and choose \"Run as administrator\".\n\n" + e.Message,
        _ => e.Message
    };

    [RelayCommand]
    private async Task ChooseStationsFolder()
    {
        if (await _platform.PickFolder("Choose the stations folder") is { } folder) await SetOption("--stations", folder);
    }

    [RelayCommand]
    private void ShowStationsFolder()
    {
        if (Report == null) return;
        Directory.CreateDirectory(StationsFolder);
        _platform.Show(StationsFolder);
    }

    [RelayCommand] private void ShowGameFolder() => _platform.Show(GameFolder!);
    [RelayCommand] private Task CopyLog() => _platform.Copy(Log);
    [RelayCommand] private void OpenPage(string page) => _platform.OpenUrl(Project + page);

    public IReadOnlyList<string> Games { get; }
    public bool HasSeveralGames => Games.Count > 1;

    public string? Game
    {
        get => _backend?.Name;
        set
        {
            if (value == null || value == _backend?.Name || IsBusy) return;
            _backend = _backends.First(b => b.Name == value);
            _settings.Backend = value;
            _settings.Save();
            _started = false;
            OnPropertyChanged();
            _ = Refresh();
        }
    }
}
