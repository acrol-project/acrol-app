namespace Acrol.App;

/// <summary>What needs a window or Windows itself. Tests use a stand-in.</summary>
public interface IPlatform
{
    Task<IReadOnlyList<string>> PickPacks();
    Task<string?> PickFolder(string title);
    Task<string?> PickFile(string title, string name);
    Task<IReadOnlyList<string>> PickFiles(string title, string kind, IReadOnlyList<string> extensions, bool several = true);

    /// <summary>Plays a WAV file in place of the one that is playing. Null only stops.</summary>
    void Play(string? file);

    void OpenUrl(string url);

    /// <summary>Opens a folder, or the folder of a file with the file selected.</summary>
    void Show(string path);

    Task Copy(string text);

    /// <summary>Makes the app light or dark. Null follows Windows.</summary>
    void SetTheme(string? theme);
    /// <summary>Moves a file, or a folder with all that is in it, to the Recycle Bin.</summary>
    void MoveToRecycleBin(string path);
}
