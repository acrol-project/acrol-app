using System.Diagnostics;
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

    private WavePlayer? _player;

    public void Play(string? file, double gainDb = 0, Making.Listening.Cut? cut = null, double from = 0)
    {
        if (!OperatingSystem.IsWindows()) return;
        _player?.Dispose();
        _player = file == null ? null : WavePlayer.Start(file, gainDb, cut, from);
    }

    public void SetGain(double gainDb)
    {
        if (OperatingSystem.IsWindows() && _player is { } player) player.GainDb = gainDb;
    }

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

    private string? _accent;
    private bool _followsWindows;

    public void SetAccent(string? accent)
    {
        if (Application.Current is not { } app) return;
        _accent = accent;
        Design.Accents.Apply(app, Design.Accents.Of(accent, app));
        if (_followsWindows || app.PlatformSettings is not { } windows) return;
        _followsWindows = true;
        // The player changes the colour of Windows: the app follows, if that is what it was asked to use.
        windows.ColorValuesChanged += (_, _) => { if (Design.Accents.Choices.All(c => c.Key != _accent)) Design.Accents.Apply(app, Design.Accents.Of(_accent, app)); };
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
