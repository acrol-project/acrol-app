namespace Acrol.App;

/// <summary>What needs a window or Windows itself. Tests use a stand-in.</summary>
public interface IPlatform
{
    Task<IReadOnlyList<string>> PickPacks();
    Task<string?> PickFolder(string title);
    Task<string?> PickFile(string title, string name);
    Task<IReadOnlyList<string>> PickFiles(string title, string kind, IReadOnlyList<string> extensions, bool several = true);

    /// <summary>Plays a WAV file in place of the one that is playing. Null only stops.</summary>
    /// <param name="gainDb">How much louder or quieter than the file is.</param>
    /// <param name="cut">The part of it that plays, and its fades. Null plays all of it as it is.</param>
    /// <param name="from">Where to start, in seconds from the start of the file.</param>
    void Play(string? file, double gainDb = 0, Making.Listening.Cut? cut = null, double from = 0);

    /// <summary>Makes what is playing louder or quieter, compared with its file, while it plays.</summary>
    void SetGain(double gainDb);

    void OpenUrl(string url);

    /// <summary>Opens a folder, or the folder of a file with the file selected.</summary>
    void Show(string path);

    Task Copy(string text);

    /// <summary>Makes the app light or dark. Null follows Windows.</summary>
    void SetTheme(string? theme);

    /// <summary>Gives the app an accent colour, by its name in the settings. Null uses the one of Windows.</summary>
    void SetAccent(string? accent);
    /// <summary>Moves a file, or a folder with all that is in it, to the Recycle Bin.</summary>
    void MoveToRecycleBin(string path);
}
