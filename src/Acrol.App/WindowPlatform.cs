using System.Diagnostics;
using Acrol.Core;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Microsoft.VisualBasic.FileIO;

namespace Acrol.App;

public sealed class WindowPlatform(Window window) : IPlatform
{
    public async Task<IReadOnlyList<string>> PickPacks() => Paths(await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
        Title = "Add stations",
        AllowMultiple = true,
        FileTypeFilter = [new FilePickerFileType("ACROL stations") { Patterns = ["*" + AcrolInfo.PackExtension] }]
    }));

    public async Task<string?> PickFolder(string title) =>
        Paths(await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title })).FirstOrDefault();

    public async Task<string?> PickFile(string title, string name) =>
        Paths(await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [new FilePickerFileType(name) { Patterns = [name] }] })).FirstOrDefault();

    private static List<string> Paths(IEnumerable<IStorageItem> items) => items.Select(i => i.TryGetLocalPath()).OfType<string>().ToList();

    public void OpenUrl(string url)
    {
        // Links also come from backends. Only web pages may be opened this way, never programs.
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http") Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    public void Show(string path) => Process.Start("explorer.exe", [path]).Dispose();

    public async Task Copy(string text)
    {
        if (window.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }

    public void MoveToRecycleBin(string file) => FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
}
