using Acrol.Authoring;
using Acrol.Core;
using Acrol.Core.Model;
using Acrol.Core.Packs;

namespace Acrol.App;

/// <summary>What the app shows of a pack.</summary>
/// <param name="ContentHash">What tells one version of a station from another.</param>
/// <param name="EditOf">For a station that the player changed: the content hash of the station as it came.</param>
/// <param name="CanRestore">Whether that station is kept, so that the change can be undone.</param>
public sealed record PackInfo(string Id, string Name, string Details, byte[]? Logo, string ContentHash = "", string? EditOf = null, bool CanRestore = false);

/// <summary>Reads packs, and puts them into the stations folder.</summary>
public static class StationFolder
{
    /// <summary>Reads a pack.</summary>
    /// <returns>The pack, or why it cannot be used.</returns>
    public static (PackInfo? Pack, string? Problem) Read(string file)
    {
        try
        {
            if (!file.EndsWith(AcrolInfo.PackExtension, StringComparison.OrdinalIgnoreCase)) return (null, $"It is not a {AcrolInfo.PackExtension} file.");
            LoadResult loaded = PackLoader.Load(file);
            if (loaded.Pack is not { } pack || loaded.HasErrors) return (null, loaded.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error)?.ToString() ?? "It cannot be read.");
            if (!pack.IsBuilt) return (null, "It is not finished: its author has to build it with ACROL first.");
            string? editOf = PackUnpacker.EditOf(file);
            return (new PackInfo(pack.Id, pack.Name, Details(pack), Logo(file, pack), pack.Build!.ContentHash, editOf, editOf != null && HashOf(OriginalOf(file)) == editOf), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, e.Message);
        }
    }

    private static string Details(StationPack pack)
    {
        static string? Count(int n, string one, string many) => n == 0 ? null : $"{n} {(n == 1 ? one : many)}";
        return string.Join(", ", new[]
        {
            Count(pack.Tracks.Count, "song", "songs"), Count(pack.Segments.Count, "host clip", "host clips"),
            Count(pack.Idents.Count, "jingle", "jingles"), Count(pack.Ads.Count, "advert", "adverts")
        }.Where(t => t != null));
    }

    private static byte[]? Logo(string file, StationPack pack)
    {
        using PackFiles files = PackFiles.Open(file);
        if (files.Find(pack.LogoSmall ?? pack.Logo) is not { } found) return null;
        using Stream s = files.OpenRead(found);
        using var memory = new MemoryStream();
        s.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Copies a pack into the folder, in place of the file given, if any.</summary>
    public static void Add(string file, string folder, string? replaces)
    {
        Directory.CreateDirectory(folder);
        string target = replaces ?? Free(Path.Combine(folder, Path.GetFileName(file)));
        if (Path.GetFullPath(file).Equals(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
        string partial = target + ".partial";
        try
        {
            File.Copy(file, partial, overwrite: true);
            File.Move(partial, target, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Where the station is kept as it came, once the player has changed it: in a folder that game tools do not look into.</summary>
    public static string OriginalOf(string file) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "originals", Path.GetFileName(file));

    /// <summary>The content hash of a finished station, or null when the file is none.</summary>
    public static string? HashOf(string file)
    {
        try { return File.Exists(file) ? PackLoader.Load(file).Pack?.Build?.ContentHash : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>Keeps a copy of a station as it is now, before a changed version takes its place.</summary>
    public static void KeepOriginal(string file)
    {
        string original = OriginalOf(file);
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        Add(file, Path.GetDirectoryName(original)!, original);
    }

    /// <summary>Puts the station back as it came. The changed version is expected to be gone or about to be replaced.</summary>
    public static void Restore(string file)
    {
        string original = OriginalOf(file);
        File.Move(original, file, overwrite: true);
        Tidy(file);
    }

    /// <summary>Takes the folder of the originals away once nothing is left in it.</summary>
    public static void Tidy(string file)
    {
        try { Directory.Delete(Path.GetDirectoryName(OriginalOf(file))!); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // other originals are still in it, or it was never there
    }

    private static string Free(string file)
    {
        string result = file;
        for (int i = 2; File.Exists(result); i++)
            result = Path.Combine(Path.GetDirectoryName(file)!, $"{Path.GetFileNameWithoutExtension(file)} ({i}){Path.GetExtension(file)}");
        return result;
    }
}
