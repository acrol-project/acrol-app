using System.Diagnostics;
using System.Text.RegularExpressions;
using Acrol.App.Design;
using Acrol.App.Making;
using Acrol.Authoring;
using Acrol.Core.Packs;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Acrol.App.ViewModels;

/// <summary>
/// The station being made. Its changes are saved when the player says so, or a moment after each one when the app is set to do that.
/// </summary>
public sealed partial class StationEditor : ObservableObject, IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);
    private readonly MakerViewModel _maker;
    private readonly StationProject _project;
    private readonly CancellationTokenSource _closed = new();
    private readonly Dictionary<string, byte[]> _pictures = [];     // not written yet, by file
    private readonly List<string> _copied = [];                    // sound files put in the folder since it was saved
    private bool _unbuiltWhenSaved;
    private int _changes;
    private SKBitmap? _logoSource, _iconSource;
    private bool _iconSourceIsSquare;       // a finished square of the logo's size, or else a picture as it came
    private string? _logoFile, _smallFile, _iconFile;       // written by this app since the station was opened; others are never overwritten
    private SoundRow? _playing;
    private CancellationTokenSource? _stopPlaying;

    public StationEditor(MakerViewModel maker, StationProject project)
    {
        (_maker, _project) = (maker, project);
        LogoPlace = new PicturePlacement(() => LogoSource() != null, () =>
        {
            MakeLogo();
            if (IconFromLogo) MakeIcon();
        });
        IconPlace = new PicturePlacement(() => IconSource() != null, MakeIcon);
        Lists =
        [
            new SoundList("tracks", "song", "Songs", "Add songs", "The songs your radio plays, in an order randomized by the game."),
            new SoundList("segments", "clip", "Host clips", "Add host clips", "Someone talking between songs. Make them fit anywhere."),
            new SoundList("idents", "jingle", "Jingles", "Add jingles", "The station's name, said or sung. At least 3 seconds long."),
            new SoundList("ads", "ad", "Adverts", "Add adverts", "Your own adverts, between songs.")
        ];
        foreach (SoundList list in Lists)
            foreach (JObject entry in project.Entries(list.Key)) list.Rows.Add(new SoundRow(this, list, entry) { Length = Built(entry) });
        _shown = Lists[0];
        _shown.IsShown = true;
        _logo = Existing("logo");
        _iconMono = project.Json["logoMono"] != null;
        _iconFromLogo = IconIsTheLogo();
        _icon = _iconMono ? Existing("logoMono") : FlatIcon();
        Identity = new EditorSection("identity", "Identity");
        Options = new EditorSection("options", "Options");
        Sections = [Identity, .. Lists.Select(l => new EditorSection(l.Key, l.Title, l)), Options];
        _current = Sections[project.Entries("tracks").Any() ? 1 : 0];     // a new station starts with its name and picture
        ShowSection(_current);
    }

    // The parts of a station, as the list at the left of the editor shows them.

    public IReadOnlyList<EditorSection> Sections { get; }
    public EditorSection Identity { get; }
    public EditorSection Songs => Sections[1];
    public EditorSection Clips => Sections[2];
    public EditorSection Jingles => Sections[3];
    public EditorSection Adverts => Sections[4];
    public EditorSection Options { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnIdentity), nameof(OnOptions), nameof(OnList))]
    private EditorSection _current;

    public bool OnIdentity => Current == Identity;
    public bool OnOptions => Current == Options;
    public bool OnList => Current.List != null;

    [RelayCommand]
    private void ShowSection(EditorSection section)
    {
        foreach (EditorSection s in Sections) s.IsCurrent = s == section;
        Current = section;
        if (section.List is not { } list) return;
        foreach (SoundList l in Lists) l.IsShown = l == list;
        Shown = list;
    }

    /// <summary>What is left to do before the station can be built, the first thing first. Each leads to its part.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Next), nameof(MoreSteps), nameof(HasMoreSteps), nameof(HasNext))]
    private IReadOnlyList<NextStep> _steps = [];

    public NextStep? Next => Steps.FirstOrDefault();
    public bool HasNext => Steps.Count > 0;
    public bool HasMoreSteps => Steps.Count > 1;
    public string MoreSteps => Steps.Count > 1 ? $"and {Steps.Count - 1} more" : "";

    [RelayCommand]
    private void GoToNext()
    {
        if (Next is not { } next) return;
        ShowSection(next.Section);
        if (OnList) Shown.Search = "";      // what needs a look must not be hidden by a search
    }

    /// <summary>Whether something changed since the station was built here. A change is in the game only once the station is built.</summary>
    internal bool HasUnbuiltChanges { get; set; }

    /// <summary>Whether the station was built just now, with nothing changed since: then the next thing to do is to update the game.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBuild))]
    private bool _isBuilt;

    public bool CanBuild => IsReady && !IsBuilt;

    public IReadOnlyList<SoundList> Lists { get; }
    public string Folder => _project.Folder;

    /// <summary>Whether this is a copy of a finished station, opened from the stations to be changed and put back.</summary>
    public bool IsCopy => _project.CopyOf != null;

    public string BuildText => "Build station";
    public static string CopyText => "You are changing a copy. Building replaces the station; the original is kept.";

    /// <summary>The length that a finished sound came with. Nothing for the player's own files, which are measured.</summary>
    private static TimeSpan Built(JObject entry) =>
        entry["durationMs"] is JValue { Type: JTokenType.Integer } ms && (long)ms is > 0 and < int.MaxValue ? TimeSpan.FromMilliseconds((long)ms) : default;
    /// <summary>Whether the folder holds what the screen shows.</summary>
    internal bool IsSaved
    {
        get => _isSaved;
        private set
        {
            if (_isSaved == value) return;
            _isSaved = value;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            SaveChangesCommand.NotifyCanExecuteChanged();
        }
    }

    private bool _isSaved = true;

    public bool HasUnsavedChanges => !IsSaved;

    /// <summary>Whether there is a Save button: not when every change is saved by itself.</summary>
    public bool ShowsSave => !_maker.AutoSaves;

    /// <summary>The setting changed. What waited for a Save is saved when saving became automatic.</summary>
    internal void AutoSaveChanged()
    {
        OnPropertyChanged(nameof(ShowsSave));
        if (_maker.AutoSaves && !IsSaved) _ = Flush();
    }

    [RelayCommand(CanExecute = nameof(HasUnsavedChanges))]
    private Task SaveChanges() => Flush();
    internal StationProject Project => _project;

    // Details. An empty box takes the field out of the file.

    public string Heading => Name.Length > 0 ? Name : "Station without a name";
    public string Name { get => Text("name"); set { if (SetText("name", value, keepEmpty: true)) OnPropertyChanged(nameof(Heading)); } }
    public string Frequency { get => Text("frequency"); set => SetText("frequency", value); }
    public string Genre { get => Text("genre"); set => SetText("genre", value); }
    public string Tagline { get => Text("tagline"); set => SetText("tagline", value); }
    public string Language { get => Text("language"); set => SetText("language", value); }
    public string Version { get => Text("version"); set => SetText("version", value); }

    /// <summary>One per line.</summary>
    public string Authors
    {
        get => string.Join("\n", (_project.Json["authors"] as JArray ?? []).Select(a => (string?)a));
        set
        {
            string[] names = (value ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (string.Join("\n", names) == Authors) return;
            if (names.Length == 0) _project.Json.Remove("authors");
            else _project.Json["authors"] = new JArray(names);
            Changed();
        }
    }

    public bool GameAds { get => GameContent("ads"); set => SetGameContent("ads", value); }
    public bool GameNews { get => GameContent("news"); set => SetGameContent("news", value); }

    private string Text(string field) => (string?)_project.Json[field] ?? "";

    private bool SetText(string field, string? value, bool keepEmpty = false)
    {
        value = (value ?? "").Trim();
        if (value == Text(field)) return false;
        if (value.Length == 0 && !keepEmpty) _project.Json.Remove(field);
        else _project.Json[field] = value;
        Changed();
        return true;
    }

    private bool GameContent(string field) => (bool?)(_project.Json["gameContent"] as JObject)?[field] == true;

    private void SetGameContent(string field, bool value)
    {
        if (value == GameContent(field)) return;
        if (_project.Json["gameContent"] is not JObject content) _project.Json["gameContent"] = content = [];
        if (value) content[field] = true;
        else content.Remove(field);
        if (content.Count == 0) _project.Json.Remove("gameContent");
        Changed();
    }

    // Hosts: the file has a list of them, the screen only a name at each clip.

    internal string HostOf(JObject clip) => (string?)Host((string?)clip["host"])?["name"] ?? "";

    private JObject? Host(string? id) => id == null ? null : _project.Entries("hosts").FirstOrDefault(h => (string?)h["id"] == id);

    internal void SetHost(JObject clip, string? name)
    {
        name = (name ?? "").Trim();
        if (name == HostOf(clip)) return;
        JObject? old = Host((string?)clip["host"]), same = _project.Entries("hosts").FirstOrDefault(h => (string?)h["name"] == name);
        bool onlyHere = old != null && _project.Entries("segments").Count(s => (string?)s["host"] == (string?)old["id"]) == 1;
        if (name.Length > 0 && same == null && onlyHere) old!["name"] = name;
        else
        {
            if (name.Length == 0) clip.Remove("host");
            else
            {
                if (same == null) _project.Add("hosts", same = new JObject { ["id"] = _project.FreeId("hosts", "host"), ["name"] = name });
                clip["host"] = (string?)same["id"];
            }
            if (onlyHere) _project.Remove("hosts", old!);
        }
        Changed();
    }

    // Saving and checking.

    /// <summary>Saved or not, in a word. With <see cref="SaveState"/> it is what the mark next to the station's name shows and says.</summary>
    [ObservableProperty] private string _saveText = "";

    [ObservableProperty] private SaveState _saveState;

    /// <summary>Why the station could not be saved. Written out next to the mark, which alone could not say it.</summary>
    [ObservableProperty] private string? _saveProblem;

    private void Says(SaveState state, string text, string? problem = null) => (SaveState, SaveText, SaveProblem) = (state, text, problem);
    [ObservableProperty] private IReadOnlyList<string> _problems = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBuild))]
    private bool _isReady;
    [ObservableProperty] private string _summary = "";

    internal async void Changed()
    {
        int change = ++_changes;
        IsSaved = false;
        HasUnbuiltChanges = true;
        IsBuilt = false;
        if (_maker.AutoSaves) Says(SaveState.Saving, "Saving");
        else Says(SaveState.Unsaved, "Not saved");
        try { await Task.Delay(SaveDelay, _closed.Token); }
        catch (OperationCanceledException) { return; }
        if (change == _changes) await Settle();
    }

    /// <summary>After a change: saved and checked, or only checked when saving waits for the player.</summary>
    internal Task Settle() => _maker.AutoSaves ? Flush() : Check();

    /// <summary>Saves now.</summary>
    /// <returns>Whether the folder holds what the screen shows.</returns>
    public bool Save()
    {
        if (IsSaved) return true;
        try
        {
            foreach ((string file, byte[] data) in _pictures) File.WriteAllBytes(_project.FullPath(file), data);
            _pictures.Clear();
            _project.Save();
            _copied.Clear();
            _unbuiltWhenSaved = HasUnbuiltChanges;
            IsSaved = true;
            Says(SaveState.Saved, "Saved");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Says(SaveState.Failed, "Not saved: " + e.Message, "Not saved: " + e.Message);
        }
        return IsSaved;
    }

    /// <summary>Saves now, and checks the station.</summary>
    public async Task Flush()
    {
        if (Save()) await Check();
    }

    /// <summary>Checks the station as the screen shows it, saved or not.</summary>
    public async Task Check()
    {
        int change = _changes;
        (string text, var pictures) = (_project.Text, new Dictionary<string, byte[]>(_pictures));
        IReadOnlyList<Diagnostic> found = (await Task.Run(() =>
        {
            try
            {
                using var files = new UnsavedFiles(Folder, text, pictures);
                return PackLoader.Load(files);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return PackLoader.Load(Folder); }      // the folder is gone: said as the loader says it
        })).Diagnostics;
        if (change == _changes) ShowProblems(found);
    }

    /// <summary>
    /// Gives up what was changed since the station was saved, for closing it. The sound files that were put in its folder for those
    /// changes are taken out again; the station file was never touched.
    /// </summary>
    internal void GiveUp()
    {
        if (IsSaved) return;
        _pictures.Clear();
        foreach (string file in _copied)
        {
            try { File.Delete(_project.FullPath(file)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // it stays in the folder, unused
        }
        _copied.Clear();
        (HasUnbuiltChanges, IsSaved) = (_unbuiltWhenSaved, true);
        Says(SaveState.None, "");
    }

    private void ShowProblems(IReadOnlyList<Diagnostic> found)
    {
        var station = new List<NextStep>();
        var rows = new Dictionary<SoundRow, string>();
        foreach (Diagnostic d in found.Where(d => d.Severity == Severity.Error))
        {
            Match place = Regex.Match(d.Path, @"^(\w+)\[(\d+)\]\.?(.*)$");
            SoundRow? row = place.Success ? Lists.FirstOrDefault(l => l.Key == place.Groups[1].Value)?.Rows.ElementAtOrDefault(int.Parse(place.Groups[2].Value)) : null;
            if (row == null) station.Add(new NextStep(Explain(d), SectionOf(d.Path)));
            else rows.TryAdd(row, Explain(d, row, place.Groups[3].Value));
        }
        foreach (SoundList list in Lists)
        {
            foreach (SoundRow row in list.Rows) row.Problem = rows.GetValueOrDefault(row);
            int bad = list.Rows.Count(r => r.Problem != null);
            if (bad > 0) station.Add(new NextStep($"{list.Title}: {bad} of {list.Rows.Count} need a look.", Sections.First(s => s.List == list)));
        }
        Steps = station.DistinctBy(s => s.Text).OrderBy(s => Sections.ToList().IndexOf(s.Section)).ToList();
        Problems = station.Select(s => s.Text).Distinct().ToList();
        IsReady = Problems.Count == 0;
        foreach (EditorSection section in Sections)
            section.Mark = Steps.Any(s => s.Section == section) ? SectionMark.Problem
                : section == Identity || section.List is { Rows.Count: > 0 } ? SectionMark.Done : SectionMark.None;
        Sum();
    }

    /// <summary>The part of the editor in which something about the station as a whole is put right.</summary>
    private EditorSection SectionOf(string path) => Regex.Match(path, @"^\w+").Value switch
    {
        "name" or "logo" or "logoMono" or "logoSmall" or "frequency" or "genre" or "tagline" or "" => Identity,
        var key when Sections.FirstOrDefault(s => s.Key == key) is { } list => list,
        _ => Options
    };

    private void Sum()
    {
        TimeSpan music = Lists[0].Rows.Aggregate(TimeSpan.Zero, (sum, r) => sum + r.Played);
        int songs = Lists[0].Rows.Count;
        Summary = $"{songs} {(songs == 1 ? "song" : "songs")}" + (music == default ? "" : $", {SoundRow.Minutes(music)} of music");
    }

    private static string Explain(Diagnostic d) => d.Path switch
    {
        "name" => "Give the station a name.",
        "tracks" when d.Code == "missing-field" => "Add a song.",
        "logo" => d.Code == "missing-field" ? "Choose a picture for the logo." : "The logo cannot be used. Choose its picture again.",
        "logoMono" or "logoSmall" => "The wheel icon cannot be used. Choose its picture again.",
        "language" => "Write the language as a code, such as en or fr-CA.",
        "version" => "Write the version as three numbers, such as 1.0.0.",
        _ => d.Path.Length == 0 ? d.Message : $"{d.Path}: {d.Message}"
    };

    private static string Explain(Diagnostic d, SoundRow row, string field) => (field, d.Code) switch
    {
        ("title", _) => "It needs a title.",
        ("artist", _) => "It needs an artist.",
        ("file", "missing-file") => $"Its file is gone: {row.File}",
        ("tracks", "unknown-reference") => "It was about a song that is no longer here. Remove it, or change it in station.json.",
        _ => d.Message
    };

    // Pictures.

    [ObservableProperty] private Bitmap? _logo;
    [ObservableProperty] private Bitmap? _icon;

    private double _iconLevel = 0.5;
    private bool _iconInverted;

    public bool HasLogo => _project.Json["logo"] != null;
    public string LogoButtonText => HasLogo ? "Change picture" : "Choose picture";

    // The logo: where the picture sits in the square.

    /// <summary>The picture the logo is made from. For a station that was opened with a logo, that logo itself.</summary>
    private SKBitmap? LogoSource()
    {
        if (_logoSource == null && (string?)_project.Json["logo"] is { } file) _logoSource = LogoMaker.Open(_project.FullPath(file));
        return _logoSource;
    }

    /// <summary>Where the logo's picture sits in its square.</summary>
    public PicturePlacement LogoPlace { get; }

    /// <summary>Where the wheel's picture sits in its square. With the logo as its picture, this comes on top of the logo's own.</summary>
    public PicturePlacement IconPlace { get; }

    // The icon of the radio wheel: the logo, or another picture; as it is, or white on black.

    /// <summary>Whether the wheel icon is made from the logo. If not, the player chose another picture for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IconSourceText), nameof(HasOwnIcon))]
    private bool _iconFromLogo = true;

    public bool HasOwnIcon => !IconFromLogo;
    public string IconSourceText => IconFromLogo ? "Made from the logo." : "Made from another picture.";

    /// <summary>White on black, like the game's own stations. Off, the wheel shows the picture in its colours.</summary>
    public bool IconMono
    {
        get => _iconMono;
        set
        {
            if (!SetProperty(ref _iconMono, value)) return;
            if (value) Suggest();
            MakeIcon();
        }
    }

    private bool _iconMono;

    public double IconLevel { get => _iconLevel; set { if (SetProperty(ref _iconLevel, value)) MakeIcon(); } }
    public bool IconInverted { get => _iconInverted; set { if (SetProperty(ref _iconInverted, value)) MakeIcon(); } }

    private Bitmap? Existing(string field)
    {
        try { return (string?)_project.Json[field] is { } file ? Show(File.ReadAllBytes(_project.FullPath(file))) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static Bitmap? Show(byte[] picture)
    {
        try { return new Bitmap(new MemoryStream(picture)); }
        catch (Exception) { return null; }      // a picture that cannot be shown is no reason to fail
    }

    private SKBitmap? Opened(string field) => (string?)_project.Json[field] is { } file ? LogoMaker.Open(_project.FullPath(file)) : null;

    /// <summary>
    /// Whether the small logo of a station that is being opened is its logo, only smaller. If it is another picture,
    /// the maker chose that one for the wheel.
    /// </summary>
    private bool IconIsTheLogo()
    {
        using SKBitmap? logo = Opened("logo"), small = Opened("logoSmall");
        if (logo == null || small == null || small.Width != small.Height) return true;
        using SKBitmap same = logo.Resize(new SKImageInfo(16, 16), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using SKBitmap other = small.Resize(new SKImageInfo(16, 16), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        double apart = same.Pixels.Zip(other.Pixels, (a, b) => Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue)).Average();
        return apart < 36;      // of 765: the same picture, made small by another program
    }

    /// <summary>The picture the icon is made from: the finished logo, or the picture chosen in its place.</summary>
    private SKBitmap? IconSource()
    {
        if (_iconSource != null) return _iconSource;
        // Opened with finished pictures: start from those.
        using SKBitmap? existing = Opened(IconFromLogo ? "logo" : "logoSmall") ?? Opened("logo");
        _iconSourceIsSquare = true;
        return _iconSource = existing == null ? null : LogoMaker.Logo(existing);
    }

    /// <summary>The square the wheel shows: its picture, placed. The caller disposes of it.</summary>
    private SKBitmap? PlacedIcon() =>
        IconSource() is not { } source ? null
        : _iconSourceIsSquare && !IconPlace.IsPlaced ? source.Copy()
        : LogoMaker.Logo(source, IconPlace.Value);

    /// <summary>The wheel icon in colour, as the game will draw it, for a station as it was opened.</summary>
    private Bitmap? FlatIcon()
    {
        try
        {
            using SKBitmap? existing = Opened("logoSmall") ?? Opened("logo");
            if (existing == null) return null;
            using SKBitmap square = LogoMaker.Logo(existing), small = LogoMaker.Small(square), flat = LogoMaker.FlatIcon(small);
            return Show(LogoMaker.Png(flat));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Starts white on black from what suits the picture.</summary>
    private void Suggest()
    {
        using SKBitmap? source = PlacedIcon();
        if (source == null) return;
        (_iconLevel, _iconInverted) = LogoMaker.Suggest(source);
        OnPropertyChanged(nameof(IconLevel));
        OnPropertyChanged(nameof(IconInverted));
    }

    [RelayCommand]
    private async Task ChooseLogo() { if (await _maker.PickPicture("Choose the logo") is { } file) await UsePicture(file); }

    [RelayCommand]
    private async Task ChooseIcon() { if (await _maker.PickPicture("Choose the wheel icon") is { } file) await UsePicture(file, onlyIcon: true); }

    /// <summary>Makes the wheel icon from the logo again, after another picture was used for it.</summary>
    [RelayCommand]
    private void UseLogoForIcon()
    {
        if (!HasLogo) return;
        IconFromLogo = true;
        IconPlace.Start();
        _iconSource = null;
        if (LogoSource() is { } picture) (_iconSource, _iconSourceIsSquare) = (LogoMaker.Logo(picture, LogoPlace.Value), true);
        if (IconSource() == null) return;
        if (IconMono) Suggest();
        MakeIcon();
    }

    /// <summary>Makes the logo and the wheel icon from a picture, or only the icon.</summary>
    public async Task UsePicture(string file, bool onlyIcon = false)
    {
        SKBitmap? picture = await Task.Run(() => LogoMaker.Open(file));
        if (picture == null)
        {
            await _maker.Dialog.Tell("This picture cannot be used", $"ACROL cannot read {Path.GetFileName(file)}. Use a PNG, JPEG, WebP, BMP or GIF picture.");
            return;
        }
        if (onlyIcon)
        {
            // Kept as it came, so that it can be placed in the square again and again.
            (_iconSource, _iconSourceIsSquare) = (picture, false);
            IconFromLogo = false;
            IconPlace.Start();
        }
        else
        {
            _logoSource?.Dispose();
            _logoSource = picture;
            LogoPlace.Start();      // a new picture starts in the middle
            MakeLogo();
            OnPropertyChanged("");
            if (!IconFromLogo) return;      // the wheel keeps the picture that was chosen for it
            IconPlace.Start();
        }
        if (IconMono) Suggest();
        MakeIcon();
    }

    private void MakeLogo()
    {
        SKBitmap logo = LogoMaker.Logo(_logoSource!, LogoPlace.Value);
        Logo = Put("logo", _logoFile ??= _project.FreeFile("logo", ".png"), logo);
        if (IconFromLogo) (_iconSource, _iconSourceIsSquare) = (logo, true);
        OnPropertyChanged(nameof(HasLogo));
        OnPropertyChanged(nameof(LogoButtonText));
    }

    /// <summary>
    /// Writes what the wheel shows. The small logo is always the wheel's picture in colour. The white-on-black icon is
    /// there only when it was asked for: a game that draws one-colour icons then takes that, and otherwise the small logo.
    /// </summary>
    private void MakeIcon()
    {
        using SKBitmap? source = PlacedIcon();
        if (source == null) return;
        using SKBitmap small = LogoMaker.Small(source);
        Put("logoSmall", _smallFile ??= _project.FreeFile("logo-small", ".png"), small, show: false);     // so that the build has nothing to convert
        if (IconMono)
        {
            using SKBitmap icon = LogoMaker.Icon(source, _iconLevel, _iconInverted);
            Icon = Put("logoMono", _iconFile ??= _project.FreeFile("logo-mono", ".png"), icon);
        }
        else
        {
            if (_project.Json.Remove("logoMono")) Changed();
            if (_iconFile != null) _pictures.Remove(_iconFile);
            using SKBitmap flat = LogoMaker.FlatIcon(small);
            Icon = Show(LogoMaker.Png(flat));
        }
    }

    private Bitmap? Put(string field, string file, SKBitmap picture, bool show = true)
    {
        byte[] png = LogoMaker.Png(picture);
        _pictures[file] = png;
        _project.Json[field] = file;
        Changed();
        return show ? Show(png) : null;
    }

    // Sounds.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemoveAll))]
    private SoundList _shown;

    [RelayCommand]
    private void ShowList(SoundList list)
    {
        foreach (SoundList l in Lists) l.IsShown = l == list;
        Shown = list;
    }

    /// <summary>Host clips, jingles and adverts can be turned off in one go. A station without songs is none.</summary>
    public bool CanRemoveAll => Shown.Key != "tracks" && Shown.Rows.Count > 0;

    [RelayCommand]
    private void RemoveAll()
    {
        SoundList list = Shown;
        if (_maker.Dialog.IsOpen || list.Key == "tracks" || list.Rows.Count == 0) return;
        List<Action> back = list.Rows.ToList().Select(Take).Reverse().ToList();        // the last one out goes back in first
        _maker.Toasts.Show($"All {list.Title.ToLowerInvariant()} removed", "Undo", () => { foreach (Action put in back) put(); });
    }

    [RelayCommand]
    private async Task AddSounds() => await Add(Shown, await _maker.Platform.PickFiles(Shown.AddText, "Sound files", SoundFiles.Extensions));

    /// <summary>
    /// Copies sound files into the station's folder and lists them. A file that looks like a sound the list already has is held
    /// back, and one question at the end asks whether to add those all the same.
    /// </summary>
    public async Task Add(SoundList list, IReadOnlyList<string> files)
    {
        if (files.Count == 0 || _maker.Dialog.IsOpen || await _maker.NeedFfmpeg("Adding sounds") is not { } ffmpeg) return;
        var failed = new List<string>();
        var twins = new List<(string File, string Why)>();
        var sizes = new Dictionary<string, long>();
        int before = list.Rows.Count;
        using var stop = new CancellationTokenSource();

        async Task All(IReadOnlyList<string> some, bool anyway)
        {
            try
            {
                for (int i = 0; i < some.Count; i++)
                {
                    _maker.Dialog.Wait(list.AddText, Path.GetFileName(some[i]), 100.0 * i / some.Count, stop.Cancel);
                    try { if (await Add(ffmpeg, list, some[i], sizes, anyway, stop.Token) is { } why) twins.Add((some[i], why)); }
                    catch (BuildException e) { failed.Add(e.Message); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add($"{Path.GetFileName(some[i])}: {e.Message}"); }
                }
            }
            catch (OperationCanceledException) { }      // what was added stays
            _maker.Dialog.Close();
            Counted();
        }

        void Counted()
        {
            list.CountChanged();
            OnPropertyChanged(nameof(CanRemoveAll));
        }

        await All(files, anyway: false);
        if (twins.Count > 0 && !stop.IsCancellationRequested)
        {
            int count = twins.Count;
            string title = count == 1 ? $"1 {list.Noun(1)} is already in this station" : $"{count} {list.Noun(count)} are already in this station";
            string text = (count == 1 ? "Add it again, or skip it?" : "Add them again, or skip them?") + (list.Rows.Count > before ? " The others are in the station." : "");
            if (await _maker.Dialog.Ask(title, text, "Add anyway", "Skip", warnings: twins.Select(t => t.Why).ToList()))
                await All(twins.Select(t => t.File).ToList(), anyway: true);
        }
        if (list.Rows.Count != before)
        {
            Changed();
            await Settle();
        }
        if (failed.Count > 0) await _maker.Dialog.Ask("Some files could not be added", list.Rows.Count > before ? "The others are in the station." : "Nothing was added.", "OK", null, warnings: failed);
    }

    /// <returns>Nothing when the file was added. Otherwise what it was held back for: the sound it looks the same as, in words.</returns>
    private async Task<string?> Add(Ffmpeg ffmpeg, SoundList list, string source, Dictionary<string, long> sizes, bool anyway, CancellationToken cancel)
    {
        if (!SoundFiles.Accepts(source)) throw new BuildException($"{Path.GetFileName(source)}: ACROL cannot use this kind of file.");
        SoundInfo info = await ffmpeg.DescribeAsync(source, cancel);
        SongLabels labels = SongLabels.From(source, info.Tags);
        if (!anyway && await Twin(list, source, labels, info.Length, sizes, cancel) is { } twin) return twin;
        string? file = await Task.Run(() => Present(list, source), cancel);
        if (file == null)
        {
            file = _project.FreeFile(Wanted(list, source), SoundFiles.PackExtension(source));
            string target = _project.FullPath(file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try
            {
                if (SoundFiles.NeedsConversion(source))
                {
                    await ffmpeg.ConvertAsync(source, target, cancel);
                    info = info with { Length = (await ffmpeg.DescribeAsync(target, cancel)).Length };
                }
                else await Task.Run(() => File.Copy(source, target), cancel);
            }
            catch
            {
                File.Delete(target);
                throw;
            }
            _copied.Add(file);
        }

        bool song = list.Key == "tracks";
        var entry = new JObject { ["id"] = _project.FreeId(list.Key, StationProject.Slug(song && labels.Title.Length > 0 ? labels.Title : Path.GetFileNameWithoutExtension(source)) ?? list.Prefix) };
        if (list.Key == "segments") entry["kind"] = "chatter";
        if (list.Key == "idents") entry["kind"] = "jingle";
        entry["file"] = file;
        if (song)
        {
            entry["title"] = labels.Title;
            entry["artist"] = labels.Artist;
            if (labels.Album != null) entry["album"] = labels.Album;
            if (labels.Year != null) entry["year"] = labels.Year;
        }
        _project.Add(list.Key, entry);
        list.Rows.Add(new SoundRow(this, list, entry) { Length = info.Length });
        return null;
    }

    // Twice the same sound. Two checks that cost next to nothing, since the title, the artist and the length are read anyway:
    // the very same file, byte for byte; or the same title and artist (for a clip, the same file name) with the same length
    // within two seconds, which also finds a song that is there as MP3 and comes again as FLAC. Not found: the same recording
    // under other tags or another name. Found though it is another sound: two versions with the same title, artist and length.
    // That is why the person is asked and may add it all the same.

    private static readonly TimeSpan SameLength = TimeSpan.FromSeconds(2);

    private async Task<string?> Twin(SoundList list, string source, SongLabels labels, TimeSpan length, Dictionary<string, long> sizes, CancellationToken cancel)
    {
        List<SoundRow> rows = list.Rows.ToList();
        if (rows.Count == 0) return null;
        string name = Path.GetFileName(source);
        if (await Task.Run(() => SameFile(rows, source, sizes), cancel) is { } same) return $"{name}: the same file as {Called(same)}";

        bool Near(SoundRow row) => row.Length == default || length == default || (row.Length - length).Duration() <= SameLength;
        if (list.Key == "tracks")
        {
            string title = Plain(labels.Title), artist = Plain(labels.Artist);
            if (title.Length == 0) return null;
            SoundRow? alike = rows.FirstOrDefault(r => Plain(r.Title) == title && Plain(r.Artist) == artist && Near(r));
            return alike == null ? null : $"{name}: the same title{(artist.Length > 0 ? ", artist" : "")} and length as {Called(alike)}";
        }
        string[] names = [Plain(Path.GetFileName(Wanted(list, source))), Plain(Path.GetFileNameWithoutExtension(source))];
        SoundRow? named = rows.FirstOrDefault(r => Near(r) && (names.Contains(Plain(r.Name)) || names.Contains(Plain(Numbered().Replace(r.Name, "")))));
        return named == null ? null : $"{name}: the same name and length as {Called(named)}";
    }

    /// <summary>The row whose file is this very file, or holds the same bytes. Sizes are looked up once for all the files of one go.</summary>
    private SoundRow? SameFile(List<SoundRow> rows, string source, Dictionary<string, long> sizes)
    {
        string full = Path.GetFullPath(source);
        long size = new FileInfo(source).Length;
        byte[]? bytes = null;
        foreach (SoundRow row in rows)
        {
            string path = Path.GetFullPath(_project.FullPath(row.File));
            if (path.Equals(full, StringComparison.OrdinalIgnoreCase)) return row;
            try
            {
                if (!sizes.TryGetValue(path, out long other)) sizes[path] = other = File.Exists(path) ? new FileInfo(path).Length : -1;
                if (other != size) continue;
                bytes ??= File.ReadAllBytes(source);
                if (File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return row;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // a sound that cannot be read is no reason to refuse another
        }
        return null;
    }

    private static string Called(SoundRow row) =>
        !row.IsSong || row.Title.Length == 0 ? row.Name : row.Artist.Length > 0 ? $"\u201c{row.Title}\u201d by {row.Artist}" : $"\u201c{row.Title}\u201d";

    /// <summary>A name as it is compared: its letters and digits, small and without accents.</summary>
    private static string Plain(string text) => string.Concat(SoundList.Fold(text).Where(char.IsLetterOrDigit));

    /// <summary>The number that a second file of the same name gets: "-2".</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"-\d+$")]
    private static partial System.Text.RegularExpressions.Regex Numbered();

    private static string Wanted(SoundList list, string source) => $"audio/{list.Prefix}-{StationProject.Slug(Path.GetFileNameWithoutExtension(source)) ?? "file"}";

    /// <summary>A file already in the folder is used where it is, and one that was copied before is not copied again.</summary>
    private string? Present(SoundList list, string source)
    {
        if (SoundFiles.NeedsConversion(source)) return null;
        string extension = SoundFiles.PackExtension(source), inside = Path.GetRelativePath(Folder, source).Replace('\\', '/');
        if (!Path.IsPathRooted(inside) && !inside.StartsWith("../", StringComparison.Ordinal) && Path.GetExtension(source).Equals(extension, StringComparison.OrdinalIgnoreCase)) return inside;
        string earlier = Wanted(list, source) + extension, path = _project.FullPath(earlier);
        return File.Exists(path) && new FileInfo(path).Length == new FileInfo(source).Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(source)) ? earlier : null;
    }

    /// <summary>Takes a sound out of the station. Its file stays in the folder, where the app may not be the only one using it.</summary>
    internal void Remove(SoundRow row)
    {
        Action back = Take(row);
        _maker.Toasts.Show($"{row.Label} removed", "Undo", back);
    }

    /// <returns>Puts it back where it was.</returns>
    private Action Take(SoundRow row)
    {
        SoundList list = row.List;
        int place = list.Rows.IndexOf(row);
        string? hostId = row.IsClip ? (string?)row.Json["host"] : null;
        JObject? host = Host(hostId);
        if (_playing == row) StopPlaying();
        if (row.IsTrimming) row.SetTrimming(false);
        if (row.IsClip) SetHost(row.Json, "");
        _project.Remove(list.Key, row.Json);
        list.Rows.Remove(row);
        Counted(list);
        return () =>
        {
            if (_closed.IsCancellationRequested || list.Rows.Contains(row)) return;
            if (_project.Json[list.Key] is not JArray entries) _project.Json[list.Key] = entries = [];
            int at = Math.Min(place, list.Rows.Count);
            entries.Insert(Math.Min(at, entries.Count), row.Json);
            list.Rows.Insert(at, row);
            if (host != null)
            {
                if (Host(hostId) == null) _project.Add("hosts", host);      // the very host it had, not a new one of the same name
                row.Json["host"] = hostId;
            }
            Counted(list);
        };
    }

    private void Counted(SoundList list)
    {
        list.CountChanged();
        OnPropertyChanged(nameof(CanRemoveAll));
        Changed();
    }

    /// <summary>Finds out how long the sounds are, for a station that was just opened.</summary>
    internal async Task Measure()
    {
        if (await _maker.GetFfmpeg() is not { } ffmpeg) return;
        try
        {
            foreach (SoundRow row in Lists.SelectMany(l => l.Rows).Where(r => r.Length == default).ToList())
                try { row.Length = (await ffmpeg.DescribeAsync(_project.FullPath(row.File), _closed.Token)).Length; }
                catch (BuildException) { }      // the check and the build explain what is wrong with it
            Sum();
        }
        catch (OperationCanceledException) { }
    }

    // Hearing a sound: listening to it, and drawing it to choose where it starts and ends.

    /// <summary>A sound as plain WAV, which can be played from any moment, and how loud it is.</summary>
    private sealed record Heard(SoundRow Row, string File, double? Loudness);

    private Heard? _heard;
    private CancellationTokenSource? _reading;
    private int _replays;

    /// <summary>How long after the last change a sound that is playing starts again.</summary>
    public static TimeSpan ReplayDelay { get; set; } = TimeSpan.FromSeconds(0.35);

    /// <summary>
    /// Decodes a sound and reads all of it once: how loud it is, what it looks like, and where its silence ends. The last one is kept,
    /// so that listening to it again starts at once.
    /// </summary>
    /// <returns>Null when ffmpeg is missing, the sound cannot be read, or something else was asked for meanwhile.</returns>
    private async Task<Heard?> Hear(SoundRow row, string what, CancellationToken cancel)
    {
        if (_heard is { } known && known.Row == row) return known;
        if (await _maker.NeedFfmpeg(what) is not { } ffmpeg) return null;
        string sound = Path.Combine(Path.GetTempPath(), $"acrol-listen-{Guid.NewGuid():N}.wav");
        try
        {
            await ffmpeg.DecodeAsync(_project.FullPath(row.File), sound, cancel);
            (SoundShape shape, double? loudness) = await Task.Run(() => Read(sound), cancel) ?? throw new BuildException("ACROL could not read this sound.");
            cancel.ThrowIfCancellationRequested();
            Forget();
            _heard = new Heard(row, sound, loudness);
            row.Shape = shape;
            return _heard;
        }
        catch (Exception e) when (e is OperationCanceledException or BuildException or IOException or UnauthorizedAccessException)
        {
            if (e is not OperationCanceledException) row.Problem = e.Message;
            Delete(sound);
            return null;
        }
    }

    private static (SoundShape, double?)? Read(string wav)
    {
        using FileStream file = File.OpenRead(wav);
        if (Listening.Open(file) is not { } found) return null;
        double? loudness = Listening.Loudness(file, found);
        float[] peaks = Listening.Peaks(file, found);
        double length = (double)found.Length / (2 * found.Channels) / found.Rate;
        (double start, double end) = Listening.WithoutSilence(peaks, length, loudness);
        return (new SoundShape(peaks, length, start, end), loudness);
    }

    private void Forget()
    {
        if (_heard is { } heard) Delete(heard.File);
        _heard = null;
    }

    private static void Delete(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // Windows clears this folder itself
    }

    /// <summary>
    /// Plays a sound as the game will: only the part between its start and its end, with its fades, at the loudness the build gives it.
    /// </summary>
    /// <param name="from">Where to start. Null starts at its beginning, or stops it when it is the one playing.</param>
    internal async Task Play(SoundRow row, double? from = null)
    {
        bool stopOnly = from == null && _playing == row;
        StopPlaying();
        if (stopOnly) return;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        (_stopPlaying, _playing, row.IsPlaying) = (stop, row, true);
        try
        {
            if (await Hear(row, "Listening", stop.Token) is { } heard)
            {
                Listening.Cut cut = row.Cut;
                double start = Math.Clamp(from ?? cut.Start, cut.Start, cut.End);
                // The build brings every sound to one loudness, then adds its own volume. Listening does the same, so that what is heard
                // here is what the game will play, and a change of the volume is heard at once.
                _maker.Platform.Play(heard.File, Listening.GainDb(heard.Loudness, (double)(row.Volume ?? 0)), cut, start);
                var clock = Stopwatch.StartNew();
                while (start + clock.Elapsed.TotalSeconds < cut.End + 0.3)
                {
                    row.Position = Math.Min(cut.End, start + clock.Elapsed.TotalSeconds);
                    await Task.Delay(30, stop.Token);
                }
            }
        }
        catch (OperationCanceledException) { }
        // Stopped to play the same sound from elsewhere: that one goes on, and the row is its own now.
        if (_playing == row && _stopPlaying != stop) return;
        (row.IsPlaying, row.Position) = (false, double.NaN);
        if (_stopPlaying == stop) StopPlaying();
    }

    /// <summary>A sound that is playing follows its volume.</summary>
    internal void VolumeChanged(SoundRow row)
    {
        if (_playing == row && row.IsPlaying && _heard?.Row == row) _maker.Platform.SetGain(Listening.GainDb(_heard.Loudness, (double)(row.Volume ?? 0)));
    }

    /// <summary>
    /// A sound got another start, end or fade. If it is playing, it plays again a moment later from where the change is heard: its
    /// beginning, or its last seconds.
    /// </summary>
    internal async void Shaped(SoundRow row, bool ending)
    {
        Changed();
        Sum();
        if (_playing != row || !row.IsPlaying) return;
        int turn = ++_replays;
        try { await Task.Delay(ReplayDelay, _closed.Token); }
        catch (OperationCanceledException) { return; }
        if (turn == _replays && _playing == row) await Play(row, ending ? row.EndingStart : row.Start);
    }

    /// <summary>Opens or closes the part of a row where its start, end and fades are chosen. One is open at a time.</summary>
    internal async Task ShowTrim(SoundRow row, bool show)
    {
        _reading?.Cancel();
        _reading = null;
        foreach (SoundRow other in Lists.SelectMany(l => l.Rows).Where(r => r.IsTrimming && r != row).ToList()) other.SetTrimming(false);
        if (!show || row.IsTrimming == show)
        {
            row.SetTrimming(show);
            return;
        }
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        _reading = reading;
        (row.IsReading, row.Problem) = (row.Shape == null, null);
        row.SetTrimming(true);
        // Drawn from what is known already while the sound is read again for listening.
        Heard? heard = await Hear(row, "Choosing where a sound starts and ends", reading.Token);
        row.IsReading = false;
        if (_reading == reading) _reading = null;
        if (heard == null && row.Shape == null && !reading.IsCancellationRequested) row.SetTrimming(false);
    }

    internal void StopPlaying()
    {
        if (_stopPlaying is not { } stop) return;
        (_stopPlaying, _playing) = (null, null);
        _maker.Platform.Play(null);
        stop.Cancel();
    }

    [RelayCommand] private void ShowFolder() => _maker.Platform.Show(Folder);
    [RelayCommand] private Task Build() => _maker.Build(this);
    [RelayCommand] private void Close() => _maker.CloseStation();

    public void Dispose()
    {
        StopPlaying();
        _closed.Cancel();
        Forget();
        _logoSource?.Dispose();
    }
}
