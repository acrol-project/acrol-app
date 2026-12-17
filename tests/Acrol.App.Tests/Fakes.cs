using System.IO.Compression;
using System.Text;
using Acrol.App.Backends;

namespace Acrol.App.Tests;

/// <summary>A backend whose game is this object.</summary>
internal sealed class FakeBackend(string stations) : IBackend
{
    public string Name { get; init; } = "acrol-fake";
    public bool GameFound { get; set; } = true;
    public bool LoaderFound { get; set; } = true;
    public string? Error { get; set; }
    public SetupProblem? Problem { get; set; }

    /// <summary>What Windows says when the game's folder is protected. Null when it is not.</summary>
    public bool? WindowsAllows { get; set; }
    public BackendException? Failure { get; set; }
    public List<GameInfo> GameList { get; set; } = [new("fake", "Fake Game", @"C:\Game")];

    /// <summary>The stations in the first game.</summary>
    public Dictionary<string, string> InGame => In(GameList[0].Id);
    public Dictionary<string, string> In(string game) => _inGames.TryGetValue(game, out var found) ? found : _inGames[game] = [];
    private readonly Dictionary<string, Dictionary<string, string>> _inGames = [];
    public List<(string Command, Dictionary<string, string> Options)> Runs { get; } = [];
    public Dictionary<string, string> LastOptions { get; private set; } = [];
    public Func<Task> WhileChanging { get; set; } = () => Task.CompletedTask;

    public Task<IReadOnlyList<GameInfo>> Games() => Task.FromResult<IReadOnlyList<GameInfo>>(GameList);

    /// <summary>How long the backend takes to look at the game.</summary>
    public TimeSpan Delay { get; set; }

    public async Task<StatusReport> Status(IReadOnlyDictionary<string, string> options)
    {
        await Task.Delay(Delay);
        LastOptions = new(options);
        if (Error != null) throw new BackendException(Error);
        Dictionary<string, string> inGame = In(options["--edition"]);
        var rows = new List<StationStatus>();
        var broken = new List<BrokenPack>();
        foreach (string file in Directory.Exists(stations) ? Directory.GetFiles(stations, "*.radiopack") : [])
        {
            if (StationFolder.Read(file).Pack is not { } p) broken.Add(new BrokenPack(file, "It is damaged."));
            else rows.Add(new StationStatus(p.Id, p.Name, inGame.ContainsKey(p.Id) ? "current" : "new", null, file));
        }
        rows.AddRange(inGame.Where(g => rows.All(r => r.Id != g.Key)).Select(g => new StationStatus(g.Key, g.Value, "removed", 1, null)).ToList());
        return new StatusReport(1, GameList.Single(g => g.Id == options["--edition"]).Name, "Story Mode only.", GameFound ? @"C:\Game" : null, stations, inGame.Count > 0,
            Problem != null || rows.Any(r => r.State != "current"), rows, broken,
            [
                new SetupCheck("game", "The game", GameFound, true, "Where the game is.", new SetupOption("--game", "Choose folder", null), []),
                new SetupCheck("loader", "Loader", LoaderFound, false, "Makes the game load mods.", null, [new SetupLink("Download page", "https://example.org/loader")]),
                new SetupCheck("cheat", "Anti-cheat is off", null, false, "Only you can tell.", null, []),
                new SetupCheck("tool", "Tool", true, true, "Makes a copy.", new SetupOption("--tool", "Choose tool.exe", "tool.exe", Shared: true), [])
            ], Problem == null ? [] : [Problem]);
    }

    public async Task<bool> Run(string command, IReadOnlyDictionary<string, string> options, Func<Question, Task<bool>> ask, Action<Step> progress, Action<string> log)
    {
        Runs.Add((command, new(options)));
        log("Started.");
        progress(new Step(0, 2, "Preparing"));
        if (Failure != null) throw Failure;
        if (!await ask(new Question([new PlannedChange(@"C:\Game\mods\stations", "your stations")], ["Something to know."], WindowsAllows == null ? null : ["permit"]))) return false;
        if (WindowsAllows == false) throw new BackendException("No.", "permission-refused");
        progress(new Step(1, 2, "Copying"));
        await WhileChanging();
        List<StationStatus> rows = [.. (await Status(options)).Stations];
        Dictionary<string, string> inGame = In(options["--edition"]);
        inGame.Clear();
        if (command == "sync") foreach (StationStatus s in rows.Where(r => r.File != null)) inGame[s.Id] = s.Name;
        Problem = null;
        return true;
    }
}

internal sealed class FakePlatform : IPlatform
{
    public List<string> Opened { get; } = [];
    public string? Copied { get; private set; }
    public List<string> Packs { get; } = [];
    public List<string> Files { get; } = [];
    public string? Playing { get; private set; }
    public string? Choice { get; set; }

    public Task<IReadOnlyList<string>> PickPacks() => Task.FromResult<IReadOnlyList<string>>(Packs);
    public Task<string?> PickFolder(string title) => Task.FromResult(Choice);
    public Task<string?> PickFile(string title, string name) => Task.FromResult(Choice);
    public Task<IReadOnlyList<string>> PickFiles(string title, string kind, IReadOnlyList<string> extensions, bool several) => Task.FromResult<IReadOnlyList<string>>([.. Files]);
    public void Play(string? file) => Playing = file;
    public void OpenUrl(string url) => Opened.Add(url);
    public void Show(string path) => Opened.Add(path);
    public Task Copy(string text) { Copied = text; return Task.CompletedTask; }
    public void MoveToRecycleBin(string file) => File.Delete(file);
}

internal static class Packs
{
    /// <summary>Writes a small station. Its audio is a generated tone.</summary>
    public static string Write(string folder, string id, string name, string? file = null, bool built = true)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, (file ?? id) + ".radiopack");
        File.Delete(path);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Add(string entry, byte[] data)
        {
            using Stream s = zip.CreateEntry(entry).Open();
            s.Write(data);
        }
        string build = built ? $$""", "build": { "tool": "test", "toolVersion": "1", "date": "2026-01-01T00:00:00Z", "contentHash": "sha256:{{new string('0', 64)}}", "loudnessTargetLufs": -16 }""" : "";
        Add("station.json", Encoding.UTF8.GetBytes($$"""
            { "specVersion": "1.0", "id": "{{id}}", "name": "{{name}}", "logo": "logo.png",
              "tracks": [ { "id": "aa", "file": "a.ogg", "title": "T", "artist": "A", "durationMs": 4000, "loudnessLufs": -16, "truePeakDb": -9 } ]{{build}} }
            """));
        Add("a.ogg", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "tone.ogg")));
        Add("logo.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 2, 0, 0, 0, 2, 0]);
        return path;
    }
}
