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

    public override string? Find(string path) =>
        path.Equals(AcrolInfo.ManifestFileName, StringComparison.OrdinalIgnoreCase) ? AcrolInfo.ManifestFileName
        : pictures.Keys.FirstOrDefault(k => k.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? _folder.Find(path);

    public override Stream OpenRead(string path) =>
        path == AcrolInfo.ManifestFileName ? new MemoryStream(Encoding.UTF8.GetBytes(manifest))
        : pictures.TryGetValue(path, out byte[]? data) ? new MemoryStream(data)
        : _folder.OpenRead(path);

    public override void Dispose() => _folder.Dispose();
}
