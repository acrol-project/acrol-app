using System.Reflection;
using System.Text;
using Acrol.App.Backends;
using Acrol.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>Where the player can be. The editor is one level below the stations: it shows the station that is open.</summary>
public enum Page { Stations, Editor, Setup, Settings }

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IReadOnlyList<IBackend> _backends;
    private readonly AppSettings _settings;
    private readonly IPlatform _platform;
    private const string Project = "https://github.com/acrol-project/";
    private readonly StringBuilder _log = new();
    private GameRow? _game;
    private Dictionary<string, (DateTime Changed, PackInfo? Pack)> _packs = [];
    private bool _started;
    private Task? _reading;
    private bool _readAgain;

    /// <param name="projects">Where stations being made are kept.</param>
    public MainViewModel(IReadOnlyList<IBackend> backends, AppSettings settings, IPlatform platform, string projects)
    {
        (_backends, _settings, _platform) = (backends, settings, platform);
        Maker = new MakerViewModel(platform, Dialog, Toasts, settings, projects, AddBuilt);
        Maker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MakerViewModel.Station)) StationOpened();
            if (e.PropertyName == nameof(MakerViewModel.Projects)) ListDrafts();
        };
        platform.SetTheme(settings.Theme);
        platform.SetAccent(settings.Accent);
    }

    public Dialog Dialog { get; } = new();
    public MakerViewModel Maker { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnStations), nameof(OnEditor), nameof(OnSetup), nameof(OnSettings), nameof(InStations), nameof(DragText))]
    private Page _page;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameName), nameof(Warning), nameof(WarningShort), nameof(IsEmpty), nameof(GameFolder), nameof(StationsFolder), nameof(IsInstalled), nameof(CanUpdate), nameof(UpdateText), nameof(Summary), nameof(Problem), nameof(HasNoStations))]
    private StatusReport? _report;

    [ObservableProperty] private IReadOnlyList<StationRow> _stations = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SetupIncomplete))]
    private IReadOnlyList<CheckRow> _checks = [];

    /// <summary>Why nothing can be shown, or null.</summary>
    [ObservableProperty] private string? _failure;

    /// <summary>Set while the game is being changed. The window must not close then.</summary>
    [ObservableProperty] private bool _isChangingGame;

    /// <summary>Set from the player's request to change the game until that is over. Looking at the game does not count.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    public bool IsReading => _reading is { IsCompleted: false };

    public bool IsIdle => !IsBusy;
    public bool OnStations => Page == Page.Stations;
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
            if (r.BrokenPacks.Count > 0) return "Remove the unusable files first.";
            if (OnlyUninstall) return "You have no stations left.";
            if (r.Stations.Count == 0) return "";
            if (!r.NeedsSync) return "The game is up to date.";
            static string N(int n) => n == 1 ? "1 station" : $"{n} stations";
            int put = r.Stations.Count(s => s.State is "new" or "changed" or "unknown"), remove = r.Stations.Count(s => s.State == "removed");
            string what = (put, remove) switch
            {
                (0, 0) => "The game needs an update.",
                (_, 0) => $"{N(put)} to add to the game.",
                (0, _) => $"{N(remove)} to remove from the game.",
                _ => $"{N(put)} to add to the game, {N(remove)} to remove."
            };
            return what + " You confirm first.";
        }
    }

    /// <summary>Windows lets no ordinary program, such as Explorer, drop files on one that runs as administrator.</summary>
    public static string DropText => Environment.IsPrivilegedProcess ? "Dropping files does not work while ACROL runs as administrator. Start it normally." : "Drop .radiopack files here to add them";

    public static string VersionText => "ACROL app " + typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    public string Log => _log.ToString();
    public bool HasLog => _log.Length > 0;

    private Dictionary<string, string> Options(GameRow game)
    {
        var options = new Dictionary<string, string>(_settings.For(game.Key)) { ["--edition"] = game.Id };
        if (_settings.Stations != null) options["--stations"] = _settings.Stations;
        return options;
    }

    /// <summary>Reads the state of the game and the stations folder again.</summary>
    [RelayCommand]
    public Task Refresh()
    {
        if (IsBusy) return Task.CompletedTask;      // it is read again afterwards
        _readAgain = true;
        return IsReading ? _reading! : _reading = ReadUntilCurrent();
    }

    private async Task ReadUntilCurrent()
    {
        while (_readAgain)
        {
            _readAgain = false;
            await Read();
        }
    }

    /// <summary>
    /// The window reads the game's state whenever it gets the focus, so also right after the player picked or dropped
    /// something. What the player does has to wait for that, never to be skipped.
    /// </summary>
    private async Task WaitForReading()
    {
        while (IsReading) await _reading!;
    }

    private async Task Read()
    {
        if (_backends.Count == 0)
        {
            Failure = "No game tool was found next to the app. Unzip the whole download again, and start the app from there.";
            return;
        }
        try
        {
            await ReadGames();
            StatusReport report = await _game!.Backend.Status(Options(_game));
            Dictionary<string, (DateTime, PackInfo?)> packs = await Task.Run(() => ReadPacks(report));
            if (_readAgain) return;     // something changed meanwhile, perhaps the game: what was read is out of date
            _packs = packs;
            StationRow[] stations = [.. report.BrokenPacks.Select(p => new StationRow(p, Remove, _platform.Show)), .. report.Stations.Select(s => new StationRow(s, s.File == null ? null : _packs[s.File].Pack, Remove, Edit, Restore, _platform.Show))];
            if (!StationRow.Same(stations, Stations)) Stations = stations;
            Report = report;
            Checks = report.Checks.Select(Row).ToList();
            Failure = null;
        }
        catch (BackendException e)
        {
            if (_readAgain) return;
            (Report, Stations, Checks, Failure) = (null, [], [], e.Message);
        }
        if (!_started && Report != null)
        {
            _started = true;
            if (SetupIncomplete) await GoTo(Page.Setup);
        }
    }

    /// <summary>Finds out which games there are, and takes the one used last, or else the first one that is installed.</summary>
    private async Task ReadGames()
    {
        var all = new List<GameRow>();
        foreach (IBackend backend in _backends)
        {
            List<GameRow> games = (await backend.Games()).Select(g => new GameRow(backend, g.Id, g.Name, g.Folder != null)).ToList();
            if (games.Count > 0) _settings.MoveToGame(backend.Name, games[0].Key);
            all.AddRange(games.Select(g => g with { Found = g.Found || _settings.For(g.Key).ContainsKey("--game") }));
        }
        if (all.Count == 0) throw new BackendException("The game tool does not name any game. Unzip the whole download again.");
        string? wanted = _game?.Key ?? _settings.Game;
        _game = all.FirstOrDefault(g => g.Key == wanted) ?? all.FirstOrDefault(g => g.Found) ?? all[0];
        List<GameRow> shown = all.Where(g => g.Found || g == _game).ToList();
        if (!shown.SequenceEqual(Games)) Games = shown;       // the list on screen closes when it is replaced
        MissingGames = all.Except(shown).Select(g => new MissingGameRow(g.Name, new AsyncRelayCommand(() => ChooseFolder(g)))).ToList();
        OnPropertyChanged(nameof(Game));
    }

    private async Task ChooseFolder(GameRow game)
    {
        if (await _platform.PickFolder($"Choose the folder of {game.Name}") is not { } folder) return;
        _settings.For(game.Key)["--game"] = folder;
        await Use(game);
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
        string key = $"{_game!.Key}/{check.Code}";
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
        if (chosen == null) return;
        // Games that were not found get it too, for when they are.
        IEnumerable<string> games = option.Shared ? (await _game!.Backend.Games()).Select(g => $"{_game.Backend.Name}/{g.Id}") : [_game!.Key];
        foreach (string game in games) _settings.For(game)[option.Option] = chosen;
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
        if (station || OnEditor && !files.All(f => f.EndsWith(AcrolInfo.PackExtension, StringComparison.OrdinalIgnoreCase))) await Maker.Drop(files);
        else await Add(files);
    }

    private Task AddBuilt(string file) => Add([file], replace: true);

    /// <summary>Puts packs into the stations folder. The game stays as it is until it is updated.</summary>
    /// <param name="replace">Whether an earlier version is replaced without a question.</param>
    public async Task Add(IReadOnlyList<string> files, bool replace = false)
    {
        if (files.Count == 0) return;
        await WaitForReading();
        if (IsBusy || Dialog.IsOpen) return;
        var added = new List<string>();
        if (Report == null)
        {
            await Dialog.Tell(files.Count == 1 ? "The station was not added" : "The stations were not added", "ACROL could not find your stations folder. Your files stay where they are.");
            return;
        }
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
            PackInfo? old = known == null ? null : _packs.GetValueOrDefault(known.File!).Pack;

            // A changed version of the station that is there, or of the one that was there before an earlier change.
            bool changesIt = pack.EditOf != null && old != null && pack.EditOf == (old.EditOf ?? old.ContentHash);
            bool losesChanges = old?.EditOf != null && !changesIt;
            if (replace && old != null && pack.ContentHash == old.ContentHash) continue;        // built again without a change
            if (losesChanges)
            {
                if (!await Dialog.Ask($"Replace your version of {known!.Name}?", "You changed this station yourself. Your version goes to the Recycle Bin, with the original that ACROL kept.", "Replace")) continue;
            }
            else if (known != null && (!replace || pack.EditOf != null && !changesIt)
                && !await Dialog.Ask($"Replace {known.Name}?", "The new file takes the place of the one you have.", "Replace")) continue;

            string folder = StationsFolder;
            try
            {
                if (losesChanges)
                {
                    Maker.Discard(pack.Id, old!.EditOf!);
                    if (old.CanRestore) _platform.MoveToRecycleBin(StationFolder.OriginalOf(known!.File!));
                    StationFolder.Tidy(known!.File!);
                    _platform.MoveToRecycleBin(known.File!);
                }
                await Task.Run(() =>
                {
                    if (changesIt && old!.EditOf == null) StationFolder.KeepOriginal(known!.File!);       // so that the player can go back
                    StationFolder.Add(file, folder, known?.File);
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                await Dialog.Tell($"{name} cannot be added", e.Message);
                continue;
            }
            added.Add(pack.Name);
            await Refresh();
            if (Report == null) return;
        }
        if (!replace) await GoTo(Page.Stations);       // a station that was just built stays open: its page says what comes next
        if (!replace && added.Count > 0) Toasts.Show(added.Count == 1 ? $"{added[0]} added" : $"{added.Count} stations added");
    }

    private async Task Remove(StationRow row)
    {
        await WaitForReading();
        if (IsBusy || Dialog.IsOpen) return;
        string after = row.State is "new" or "broken" ? "" : " It stays in the game until you update the game.";
        string what = row.CanRestore ? "Its file goes to the Recycle Bin, and so does the original that ACROL kept." : "Its file goes to the Recycle Bin.";
        if (!await Dialog.Ask($"Remove {row.Name}?", what + after, "Remove", danger: true)) return;
        try
        {
            _platform.MoveToRecycleBin(row.File!);
            if (row.CanRestore) _platform.MoveToRecycleBin(StationFolder.OriginalOf(row.File!));
            StationFolder.Tidy(row.File!);
            // The copy in which a station from someone else was changed has nothing left to change. A station of the player's own keeps its folder, as a draft.
            if (row.Pack is { } pack) Maker.Discard(pack.Id, pack.EditOf ?? pack.ContentHash);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { await Dialog.Tell("The file was not removed", e.Message); }
        await Refresh();
    }

    /// <summary>Opens a station in the station maker. A station that someone else made is changed in a copy.</summary>
    private async Task Edit(StationRow row)
    {
        await WaitForReading();
        if (IsBusy || Dialog.IsOpen || row.File is not { } file || row.Pack is not { } pack) return;
        await Maker.EditStation(file, pack);        // the page follows the station that is open
    }

    /// <summary>Puts a station back as it came, in place of the version that the player made of it.</summary>
    private async Task Restore(StationRow row)
    {
        await WaitForReading();
        if (IsBusy || Dialog.IsOpen || row.File is not { } file || row.Pack is not { EditOf: { } original } pack) return;
        string after = row.State == "new" ? "" : " The game follows when you update it.";
        if (!await Dialog.Ask($"Restore the original {row.Name}?", "Your version goes to the Recycle Bin. The station becomes what it was before." + after, "Restore")) return;
        try
        {
            if (await Task.Run(() => StationFolder.HashOf(StationFolder.OriginalOf(file))) != original) throw new IOException("The original that ACROL kept is no longer there.");
            Maker.Discard(pack.Id, original);
            _platform.MoveToRecycleBin(file);
            await Task.Run(() => StationFolder.Restore(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { await Dialog.Tell("The original was not put back", e.Message); }
        await Refresh();
    }

    [RelayCommand]
    private Task Update() => OnlyUninstall ? Uninstall()
        : Change("sync", $"Updating {GameName}", $"Update {GameName}?", "Update game", $"{GameName} is up to date", "Start it in Story Mode to hear your stations.");

    [RelayCommand]
    private Task Uninstall() =>
        Change("uninstall", $"Taking ACROL out of {GameName}", $"Take ACROL out of {GameName}?", "Take out", $"ACROL is out of {GameName}", "Your station files were not touched.");

    private async Task Change(string command, string waiting, string question, string yes, string done, string doneText)
    {
        await WaitForReading();
        if (IsBusy || Dialog.IsOpen || _game == null) return;
        IsBusy = true;
        _log.Clear();
        string? title = null, text = null;
        try
        {
            var options = Options(_game);
            if (command == "sync" && Report?.Problems.FirstOrDefault(p => p.SyncOption != null)?.SyncOption is { } option) options[option] = "";
            Dialog.Wait(waiting, "Looking at the game", 0);
            bool changed = await _game.Backend.Run(command, options, async q =>
            {
                bool sync = command == "sync";
                static string Files(int n) => n == 1 ? "1 file" : $"{n} files";
                string[] notes = q.NeedsPermission ? [$"Windows will ask for your permission, once for this game. It covers the mods folder and nothing else."] : [];
                IReadOnlyList<string> warnings = sync && Warning is { Length: > 0 } warning ? [warning, .. q.Warnings] : q.Warnings;
                bool go = await Dialog.Ask(question, "The game's own files are not touched.", yes, "Cancel", q.Changes, warnings, q.NeedsPermission, danger: !sync,
                    changesTitle: sync ? $"{Files(q.Changes.Count)} will be written" : $"{Files(q.Changes.Count)} will be removed", notes: notes);
                IsChangingGame = go;
                if (go) Dialog.Wait(waiting, q.NeedsPermission ? "Windows is asking for your permission" : "Starting", 0);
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
        if (title == done && command == "sync" && await OthersToUpdate() is { Count: > 0 } others) text += $"\n\nStill with the old stations: {string.Join(", ", others)}. Switch to that game to update it too.";
        if (title != null) await Dialog.Tell(title, text!);
    }

    /// <summary>Other games that have ACROL in them, but not the latest stations.</summary>
    private async Task<List<string>> OthersToUpdate()
    {
        var names = new List<string>();
        foreach (GameRow game in Games.Where(g => g != _game))
        {
            try
            {
                if (await game.Backend.Status(Options(game)) is { Installed: true, NeedsSync: true }) names.Add(game.Name);
            }
            catch (BackendException) { }        // seen when the player switches to it
        }
        return names;
    }

    /// <summary>Backends explain problems in terms of their own options. Here the player has buttons instead.</summary>
    private static string Explain(BackendException e) => e.Code switch
    {
        "game-running" => "The game is running. Close it, then try again.",
        "tool-missing" => "A program that ACROL needs is missing. See Setup.",
        "game-not-found" => "The game was not found. See Setup.",
        "permission-refused" => "Windows was not given permission, so nothing was changed. Try again whenever you like.",
        "access-denied" => "Windows does not let ACROL write there.\n\n" + e.Message,
        _ => e.Message
    };

    [RelayCommand]
    private async Task ChooseStationsFolder()
    {
        if (await _platform.PickFolder("Choose the stations folder") is not { } folder) return;
        _settings.Stations = folder;
        _settings.Save();
        await Refresh();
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

    /// <summary>The games to choose from: those that are on this computer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeveralGames))]
    private IReadOnlyList<GameRow> _games = [];

    [ObservableProperty] private IReadOnlyList<MissingGameRow> _missingGames = [];

    public bool HasSeveralGames => Games.Count > 1;

    public GameRow? Game
    {
        get => _game;
        set
        {
            if (value != null && value.Key != _game?.Key && !IsBusy) _ = Use(value);
        }
    }

    private Task Use(GameRow game)
    {
        _game = game;
        _settings.Game = game.Key;
        _settings.Save();
        _started = false;
        OnPropertyChanged(nameof(Game));
        return Refresh();
    }
}
