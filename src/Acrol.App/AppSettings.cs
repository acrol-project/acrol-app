using System.Text.Json;

namespace Acrol.App;

/// <summary>What the app remembers, in one small file.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string? _file;

    /// <summary>The game used last, as "backend/game".</summary>
    public string? Game { get; set; }

    /// <summary>Where the player keeps their stations, for all games. Null for the usual place.</summary>
    public string? Stations { get; set; }

    /// <summary>Options to pass for each game, such as its folder, by "backend/game".</summary>
    public Dictionary<string, Dictionary<string, string>> Options { get; set; } = [];

    /// <summary>Checks the player has ticked, as "backend/game/code".</summary>
    public HashSet<string> Ticked { get; set; } = [];

    /// <summary>The ffmpeg that was chosen by hand, for the station maker.</summary>
    public string? Ffmpeg { get; set; }

    /// <summary>"light" or "dark". Null to follow Windows.</summary>
    public string? Theme { get; set; }

    /// <summary>The accent colour by its name, such as "violet". Null to use the one of Windows.</summary>
    public string? Accent { get; set; }

    /// <summary>Whether a station being made is saved at every change. Without it there is a Save button, and a question before unsaved changes are left.</summary>
    public bool AutoSave { get; set; }

    /// <summary>Folders of stations being made, the last one first.</summary>
    public List<string> Projects { get; set; } = [];

    public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ACROL", "app.json");

    /// <summary>Reads the file. A missing or damaged one gives the defaults: nothing in it is worth an error.</summary>
    public static AppSettings Load(string file)
    {
        AppSettings? settings = null;
        try { settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Json); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        settings ??= new AppSettings();
        settings.Options ??= [];
        settings.Ticked ??= [];
        settings.Projects ??= [];
        settings._file = file;
        return settings;
    }

    public void Save()
    {
        if (_file == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // asked again next time
    }

    public Dictionary<string, string> For(string game) => Options.TryGetValue(game, out var found) && found != null ? found : Options[game] = [];

    /// <summary>Version 0.2 knew one game for each backend, and kept everything under the backend's name alone.</summary>
    public void MoveToGame(string backend, string game)
    {
        if (Options.Remove(backend, out Dictionary<string, string>? options) && options != null)
        {
            if (options.Remove("--stations", out string? stations)) Stations ??= stations;
            Options.TryAdd(game, options);
        }
        foreach (string old in Ticked.Where(t => t.StartsWith(backend + "/", StringComparison.Ordinal) && t.Count(c => c == '/') == 1).ToList())
        {
            Ticked.Remove(old);
            Ticked.Add(game + old[backend.Length..]);
        }
    }
}
