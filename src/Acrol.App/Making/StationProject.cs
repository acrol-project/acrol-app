using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Acrol.Authoring;
using Acrol.Core;
using Acrol.Core.Packs;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Acrol.App.Making;

/// <summary>
/// A station being made: an ordinary folder with a station.json. Changes are made to the JSON itself, so that whatever
/// the app does not know, such as fields written by hand, stays in the file.
/// </summary>
public sealed class StationProject
{
    private static readonly string[] CannotBeEdited = ["missing-manifest", "invalid-json", "wrong-type", "unsupported-version", "unreadable-pack"];
    private string _text;

    private StationProject(string folder, JObject json, string text) => (Folder, Json, _text) = (folder, json, text);

    public string Folder { get; }

    /// <summary>
    /// For a copy of a finished station, unpacked to be changed: the content hash of the station as it came.
    /// Null for a station that is made here from the player's own files.
    /// </summary>
    public string? CopyOf { get; private init; }
    public JObject Json { get; }
    public string Id => (string?)Json["id"] ?? "";
    private string ManifestFile => Path.Combine(Folder, AcrolInfo.ManifestFileName);

    /// <summary>Starts a station in a new folder.</summary>
    public static StationProject Create(string parent, string name)
    {
        string folder = FreeFolder(parent, Slug(name) ?? "station-" + Guid.NewGuid().ToString("N")[..6]);       // a name without Latin letters
        Directory.CreateDirectory(folder);
        var json = new JObject
        {
            ["specVersion"] = AcrolInfo.SpecVersion, ["id"] = Path.GetFileName(folder), ["name"] = name.Trim(), ["version"] = "1.0.0", ["tracks"] = new JArray()
        };
        var project = new StationProject(folder, json, "");
        project.Save();
        return project;
    }

    /// <summary>A folder that does not exist yet, named after an id.</summary>
    public static string FreeFolder(string parent, string id)
    {
        string folder = Path.Combine(parent, id);
        for (int i = 2; Directory.Exists(folder) || File.Exists(folder); i++) folder = Path.Combine(parent, $"{id}-{i}");
        return folder;
    }

    /// <summary>Unpacks a finished station into a new folder, to be changed there.</summary>
    /// <returns>The folder.</returns>
    public static string Unpack(string pack, string parent, string id)
    {
        string folder = FreeFolder(parent, id);
        Directory.CreateDirectory(parent);
        PackUnpacker.Unpack(pack, folder);
        return folder;
    }

    /// <summary>Which station a folder holds, and of which finished station it is a copy, if any. Nulls when it holds none.</summary>
    public static (string? Id, string? CopyOf) Describe(string folder)
    {
        try
        {
            JObject json = JObject.Parse(File.ReadAllText(Path.Combine(folder, AcrolInfo.ManifestFileName)));
            return (json["id"] is JValue { Type: JTokenType.String } id ? (string?)id : null, PackUnpacker.EditOf(json) ?? PackUnpacker.UnpackedFrom(folder));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return (null, null); }
    }

    /// <summary>Opens a folder.</summary>
    /// <returns>The station, or why it cannot be edited here.</returns>
    public static (StationProject? Project, string? Problem) Open(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return (null, "It is not a folder.");
            if (!File.Exists(Path.Combine(folder, AcrolInfo.ManifestFileName))) return (null, $"There is no {AcrolInfo.ManifestFileName} in this folder, so it is not a station.");
            if (PackLoader.Load(folder).Diagnostics.FirstOrDefault(d => CannotBeEdited.Contains(d.Code)) is { } problem) return (null, problem.ToString());
            string text = File.ReadAllText(Path.Combine(folder, AcrolInfo.ManifestFileName));
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            JObject json = JObject.Load(reader);
            if (json["build"] != null) return (null, "This is a finished station. Open the folder it was made from.");
            return (new StationProject(folder, json, text) { CopyOf = PackUnpacker.EditOf(json) ?? PackUnpacker.UnpackedFrom(folder) }, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return (null, e.Message);
        }
    }

    /// <summary>The name of the station in a folder, or null when there is none.</summary>
    public static string? NameIn(string folder)
    {
        try { return (string?)JObject.Parse(File.ReadAllText(Path.Combine(folder, AcrolInfo.ManifestFileName)))["name"] ?? Path.GetFileName(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return null; }
    }

    /// <summary>Whether someone else wrote the file since the app did.</summary>
    public bool ChangedOutside()
    {
        try { return File.ReadAllText(ManifestFile) != _text; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The station file as saving would write it.</summary>
    public string Text => Json.ToString(Formatting.Indented) + "\n";

    public void Save()
    {
        string text = Text, partial = ManifestFile + ".partial";
        if (text == _text) return;
        File.WriteAllText(partial, text);
        File.Move(partial, ManifestFile, overwrite: true);
        _text = text;
    }

    public IEnumerable<JObject> Entries(string list) => (Json[list] as JArray ?? []).OfType<JObject>();

    public void Add(string list, JObject entry)
    {
        if (Json[list] is not JArray array) Json[list] = array = [];
        array.Add(entry);
    }

    /// <summary>Takes an entry out of its list, and the list out of the file when it is empty and not required.</summary>
    public void Remove(string list, JObject entry)
    {
        entry.Remove();
        if (list != "tracks" && Json[list] is JArray { Count: 0 }) Json.Remove(list);
    }

    /// <summary>An id that no other entry of the list has.</summary>
    public string FreeId(string list, string wanted)
    {
        HashSet<string?> used = Entries(list).Select(e => (string?)e["id"]).ToHashSet();
        string id = wanted;
        for (int i = 2; used.Contains(id); i++) id = $"{wanted}-{i}";
        return id;
    }

    /// <summary>A path in the folder, with forward slashes, that no file has yet.</summary>
    public string FreeFile(string wanted, string extension)
    {
        string file = wanted + extension;
        for (int i = 2; File.Exists(FullPath(file)); i++) file = $"{wanted}-{i}{extension}";
        return file;
    }

    public string FullPath(string file) => Path.Combine(Folder, file.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Turns any text into an id: "Été à Paris!" becomes "ete-a-paris". Null when nothing usable is left.</summary>
    public static string? Slug(string text)
    {
        var plain = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        string slug = Regex.Replace(plain.ToString(), "-+", "-").Trim('-');
        if (slug.Length > 40) slug = slug[..40].TrimEnd('-');
        return slug.Length < 2 ? null : slug;
    }
}
