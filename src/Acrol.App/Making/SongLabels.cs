using System.Text.RegularExpressions;

namespace Acrol.App.Making;

/// <summary>What a sound file says about itself, in its tags or else in its name.</summary>
public sealed record SongLabels(string Title, string Artist, string? Album, int? Year)
{
    private const int Longest = 120;

    public static SongLabels From(string fileName, IReadOnlyDictionary<string, string> tags)
    {
        string name = Regex.Replace(Path.GetFileNameWithoutExtension(fileName).Replace('_', ' '), @"^\d{1,3}(\.\s*|\s*-\s+|\s+)(?=\S)", "").Trim();
        string[] parts = name.Split(" - ", 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        (string artist, string title) = parts.Length == 2 ? (parts[0], parts[1]) : ("", name);
        Match year = Regex.Match(Tag("date") ?? Tag("year") ?? "", @"^[1-9]\d{3}");
        return new SongLabels(Tag("title") ?? Clean(title) ?? "", Tag("artist") ?? Tag("album_artist") ?? Clean(artist) ?? "", Tag("album"), year.Success ? int.Parse(year.Value) : null);

        string? Tag(string key) => tags.TryGetValue(key, out string? value) ? Clean(value) : null;
    }

    private static string? Clean(string text)
    {
        text = new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        if (text.Length > Longest) text = text[..Longest].Trim();
        return text.Length == 0 ? null : text;
    }
}
