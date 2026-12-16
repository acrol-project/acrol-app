using Acrol.Core;
using Acrol.Core.Model;
using Acrol.Core.Packs;

namespace Acrol.App;

/// <summary>What the app shows of a pack.</summary>
public sealed record PackInfo(string Id, string Name, string Details, byte[]? Logo);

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
            return (new PackInfo(pack.Id, pack.Name, Details(pack), Logo(file, pack)), null);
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

    private static string Free(string file)
    {
        string result = file;
        for (int i = 2; File.Exists(result); i++)
            result = Path.Combine(Path.GetDirectoryName(file)!, $"{Path.GetFileNameWithoutExtension(file)} ({i}){Path.GetExtension(file)}");
        return result;
    }
}
