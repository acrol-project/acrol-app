using System.Text.Json;

namespace Acrol.App;

/// <summary>What the app remembers, in one small file.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string? _file;

    /// <summary>The backend used last.</summary>
    public string? Backend { get; set; }

    /// <summary>Options to pass to each backend, such as the game folder, by backend.</summary>
    public Dictionary<string, Dictionary<string, string>> Options { get; set; } = [];

    /// <summary>Checks the player has ticked, as "backend/code".</summary>
    public HashSet<string> Ticked { get; set; } = [];

    /// <summary>The ffmpeg that was chosen by hand, for the station maker.</summary>
    public string? Ffmpeg { get; set; }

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

    public Dictionary<string, string> For(string backend) => Options.TryGetValue(backend, out var found) && found != null ? found : Options[backend] = [];
}
