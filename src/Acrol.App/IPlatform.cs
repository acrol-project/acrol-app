namespace Acrol.App;

/// <summary>What needs a window or Windows itself. Tests use a stand-in.</summary>
public interface IPlatform
{
    Task<IReadOnlyList<string>> PickPacks();
    Task<string?> PickFolder(string title);
    Task<string?> PickFile(string title, string name);
    void OpenUrl(string url);

    /// <summary>Opens a folder, or the folder of a file with the file selected.</summary>
    void Show(string path);

    Task Copy(string text);
    void MoveToRecycleBin(string file);
}
