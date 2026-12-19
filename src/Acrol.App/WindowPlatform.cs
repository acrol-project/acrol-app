using System.Diagnostics;
using System.Runtime.InteropServices;
using Acrol.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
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

    public async Task<IReadOnlyList<string>> PickFiles(string title, string kind, IReadOnlyList<string> extensions, bool several) => Paths(await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
        Title = title,
        AllowMultiple = several,
        FileTypeFilter = [new FilePickerFileType(kind) { Patterns = extensions.Select(e => "*" + e).ToList() }]
    }));

    private static List<string> Paths(IEnumerable<IStorageItem> items) => items.Select(i => i.TryGetLocalPath()).OfType<string>().ToList();

    public void Play(string? file)
    {
        const uint async = 0x1, noDefault = 0x2, fileName = 0x20000;
        if (OperatingSystem.IsWindows()) PlaySound(file, 0, file == null ? 0 : async | noDefault | fileName);
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string? sound, nint module, uint flags);

    public void OpenUrl(string url)
    {
        // Links also come from backends. Only web pages may be opened this way, never programs.
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http") Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    public void Show(string path)
    {
        // A file is shown selected in its folder. Opening it would start whatever program Windows has for it.
        if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose();
        else Process.Start("explorer.exe", [path]).Dispose();
    }

    public void SetTheme(string? theme)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = theme switch { "light" => ThemeVariant.Light, "dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };
    }

    public async Task Copy(string text)
    {
        if (window.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }

    public void MoveToRecycleBin(string path)
    {
        if (Directory.Exists(path)) FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        else FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }
}
