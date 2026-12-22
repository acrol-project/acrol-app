using System.Text;
using Acrol.Core;
using Acrol.Core.Packs;

namespace Acrol.App.Making;

/// <summary>
/// A station's folder as it would be once saved: the station file as it is on the screen, and the pictures that are not written
/// yet. For checking a station without saving it.
/// </summary>
internal sealed class UnsavedFiles(string folder, string manifest, IReadOnlyDictionary<string, byte[]> pictures) : PackFiles
{
    private readonly PackFiles _folder = Open(folder);
    private readonly string _root = Path.GetFullPath(folder);
    private readonly Dictionary<(string Folder, bool Files), Dictionary<string, string>> _listings = [];

    public override string? Find(string path) =>
        path.Equals(AcrolInfo.ManifestFileName, StringComparison.OrdinalIgnoreCase) ? AcrolInfo.ManifestFileName
        : pictures.Keys.FirstOrDefault(k => k.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? InFolder(path);

    /// <summary>
    /// The file as it is spelled in the folder, found one level at a time as a folder of a station is always read. Each folder is
    /// listed once for the whole check and not once for every sound, which is what keeps a station of a thousand songs quick.
    /// </summary>
    private string? InFolder(string path)
    {
        string at = _root, found = "";
        string[] parts = path.Split('/');
        lock (_listings)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                bool files = i == parts.Length - 1;
                if (!_listings.TryGetValue((at, files), out Dictionary<string, string>? names))
                {
                    names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (Directory.Exists(at))
                        foreach (string entry in files ? Directory.GetFiles(at) : Directory.GetDirectories(at)) names[Path.GetFileName(entry)] = Path.GetFileName(entry);
                    _listings[(at, files)] = names;
                }
                if (!names.TryGetValue(parts[i], out string? name)) return null;
                at = Path.Combine(at, name);
                found = i == 0 ? name : found + "/" + name;
            }
        }
        return found;
    }

    public override Stream OpenRead(string path) =>
        path == AcrolInfo.ManifestFileName ? new MemoryStream(Encoding.UTF8.GetBytes(manifest))
        : pictures.TryGetValue(path, out byte[]? data) ? new MemoryStream(data)
        : _folder.OpenRead(path);

    public override void Dispose() => _folder.Dispose();
}
