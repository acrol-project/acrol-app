using System.Reflection;
using Acrol.App.Making;
using Acrol.Authoring;
using Acrol.Core;
using Acrol.Core.Packs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>A folder in which a station is made.</summary>
/// <param name="CopyOf">The content hash of the finished station it is a copy of, when it was opened from the stations to be changed.</param>
/// <param name="Logo">Its logo, as the bytes of a picture.</param>
public sealed record ProjectRow(string Name, string Folder, IAsyncRelayCommand OpenCommand, string? Id = null, string? CopyOf = null, byte[]? Logo = null);

/// <summary>The station maker: the folders in which stations are made, and the station that is open.</summary>
/// <param name="projects">Where new stations go.</param>
/// <param name="add">Puts a finished station into the stations folder.</param>
public sealed partial class MakerViewModel(IPlatform platform, Dialog dialog, Toasts toasts, AppSettings settings, string projects, Func<string, Task> add) : ObservableObject
{
    public Toasts Toasts => toasts;

    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];
    private const int Remembered = 20;

    public Dialog Dialog => dialog;
    internal IPlatform Platform => platform;

    /// <summary>Whether every change to a station is saved by itself.</summary>
    internal bool AutoSaves => settings.AutoSave;

    /// <summary>
    /// Before the open station is closed. Its changes are saved when that is the setting; otherwise the player says what becomes of them.
    /// </summary>
    /// <returns>False to stay in the station.</returns>
    public async Task<bool> MayClose()
    {
        if (Station is not { IsSaved: false } station) return true;
        if (settings.AutoSave)
        {
            station.Save();
            return true;
        }
        if (dialog.IsOpen) return false;
        station.StopPlaying();
        switch (await dialog.Choose($"Save the changes to {station.Heading}?", "Changes you do not save are lost.", "Save", "Don't save"))
        {
            case true:
                if (station.Save()) return true;
                await dialog.Tell("The station was not saved", station.SaveText);
                return false;
            case false:
                station.GiveUp();
                return true;
            default:
                return false;
        }
    }
    private Ffmpeg? _ffmpeg;

    /// <summary>Why ffmpeg cannot be used, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanWork), nameof(FfmpegText))]
    private string? _ffmpegProblem;

    public bool CanWork => FfmpegProblem == null;

    private const string NoFfmpeg = "ffmpeg is not on this computer. It is a free program that reads and writes sound files.";

    /// <summary>What the page says about a missing ffmpeg. A station can still be changed in the ways that convert nothing.</summary>
    public string? FfmpegText => FfmpegProblem == NoFfmpeg ? "Adding and playing sounds needs ffmpeg, a free program. The rest works without it." : FfmpegProblem;

    /// <summary>Looks for ffmpeg on this computer. Tests replace it.</summary>
    internal Func<string?> LocateFfmpeg { get; set; } = Ffmpeg.Locate;
    public string ProjectsFolder => projects;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListShown), nameof(FfmpegText))]
    private StationEditor? _station;

    public bool IsListShown => Station == null;

    /// <summary>Whether the player is typing the name of a new station.</summary>
    [ObservableProperty] private bool _isNaming;

    [RelayCommand]
    private void StartNaming() => IsNaming = true;

    [RelayCommand]
    private void CancelNaming() => (IsNaming, NewName) = (false, "");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProjects))]
    private IReadOnlyList<ProjectRow> _projects = [];

    public bool HasProjects => Projects.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private string _newName = "";

    /// <summary>Looks again at what can change while the app is not in front: ffmpeg, the folders, and the open file.</summary>
    [RelayCommand]
    public async Task Look()
    {
        await GetFfmpeg();
        Projects = await Task.Run(FindProjects);
        if (Station is { IsSaved: true } station && !dialog.IsOpen && station.Project.ChangedOutside()) await OpenStation(station.Folder);
    }

    /// <summary>Finds ffmpeg the first time. Null when it cannot be used; the page then says why.</summary>
    internal async Task<Ffmpeg?> GetFfmpeg()
    {
        if (_ffmpeg != null) return _ffmpeg;
        string? program = settings.Ffmpeg is { } chosen && File.Exists(chosen) ? chosen : LocateFfmpeg();
        try
        {
            if (program == null) throw new BuildException(NoFfmpeg);
            _ffmpeg = await Ffmpeg.FindAsync(program, CancellationToken.None);
            FfmpegProblem = null;
        }
        catch (BuildException e) { FfmpegProblem = e.Message; }
        return _ffmpeg;
    }

    /// <summary>Gives ffmpeg for something that cannot be done without it, or says so.</summary>
    internal async Task<Ffmpeg?> NeedFfmpeg(string what)
    {
        Ffmpeg? ffmpeg = await GetFfmpeg();
        if (ffmpeg == null && !dialog.IsOpen) await dialog.Tell($"{what} needs ffmpeg", FfmpegProblem + " The top of the page has the buttons to get it.");
        return ffmpeg;
    }

    [RelayCommand] private void DownloadFfmpeg() => platform.OpenUrl("https://ffmpeg.org/download.html");

    [RelayCommand]
    private async Task ChooseFfmpeg()
    {
        if (await platform.PickFile("Choose ffmpeg.exe", "ffmpeg.exe") is not { } file) return;
        settings.Ffmpeg = file;
        settings.Save();
        await Look();
    }

    /// <summary>The folders that may hold a station: those that were opened before, and those where new stations go.</summary>
    private List<string> KnownFolders()
    {
        IEnumerable<string> here = [];
        try { if (Directory.Exists(projects)) here = Directory.GetDirectories(projects); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return settings.Projects.ToList().Concat(here).DistinctBy(f => f.TrimEnd('\\', '/').ToUpperInvariant()).ToList();
    }

    private List<ProjectRow> FindProjects() =>
        KnownFolders().Select(f => (Folder: f, Name: StationProject.NameIn(f))).Where(p => p.Name != null).Select(p =>
        {
            (string? id, string? copyOf) = StationProject.Describe(p.Folder);
            return new ProjectRow(p.Name!, p.Folder, new AsyncRelayCommand(() => OpenStation(p.Folder)), id, copyOf, LogoIn(p.Folder));
        }).ToList();

    private static byte[]? LogoIn(string folder)
    {
        try
        {
            return (string?)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(folder, AcrolInfo.ManifestFileName)))["logo"] is { Length: > 0 } logo
                && Path.GetFullPath(Path.Combine(folder, logo)) is var file && file.StartsWith(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase) && File.Exists(file) ? File.ReadAllBytes(file) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException or ArgumentException) { return null; }
    }

    /// <summary>Whether a folder is one that the app made, where new stations go. Others are the player's own and are never removed.</summary>
    public bool Owns(string folder) => Path.GetDirectoryName(Path.GetFullPath(folder).TrimEnd('\\', '/'))?.Equals(Path.GetFullPath(projects).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Takes a folder off the list. One that the app made goes to the Recycle Bin; the player's own stays where it is.</summary>
    public void Remove(string folder)
    {
        if (Station != null && Station.Folder.Equals(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) CloseStation();
        if (Owns(folder))
        {
            try { platform.MoveToRecycleBin(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return; }       // it stays, and can be opened from the list
        }
        settings.Projects = settings.Projects.Where(f => !f.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
        settings.Save();
        Projects = FindProjects();
    }

    /// <summary>The folder in which a station of the stations folder is changed.</summary>
    /// <param name="original">The content hash of the station as it came.</param>
    /// <param name="orOwn">Whether the folder that the player makes this station in will do: for a station that is no changed version of another.</param>
    private string? FolderOf(string id, string original, bool orOwn)
    {
        string? own = null;
        foreach (string folder in KnownFolders())
        {
            (string? found, string? copyOf) = StationProject.Describe(folder);
            if (found != id) continue;
            if (copyOf == original) return folder;
            if (copyOf == null) own ??= folder;
        }
        return orOwn ? own : null;
    }

    /// <summary>
    /// Opens a station of the stations folder to change it: in the folder it is made in when that is known, or else in
    /// a copy that is unpacked for it once.
    /// </summary>
    /// <returns>Whether it is open.</returns>
    public async Task<bool> EditStation(string file, PackInfo pack)
    {
        if (dialog.IsOpen) return false;
        string original = pack.EditOf ?? pack.ContentHash;
        string? folder = await Task.Run(() => FolderOf(pack.Id, original, orOwn: pack.EditOf == null));
        if (folder == null)
        {
            dialog.Wait($"Opening {pack.Name}", "Making a copy to change. The station stays as it is until you build.", 0);
            string? problem = null;
            try { folder = await Task.Run(() => StationProject.Unpack(file, projects, pack.Id)); }
            catch (Exception e) when (e is BuildException or IOException or UnauthorizedAccessException or InvalidDataException) { problem = e.Message; }
            dialog.Close();
            if (folder == null)
            {
                await dialog.Tell("This station cannot be opened", problem!);
                return false;
            }
        }
        await OpenStation(folder);
        return Station != null && Station.Folder.Equals(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Moves the copy in which a station was changed to the Recycle Bin, because the changes are given up.</summary>
    /// <param name="original">The content hash of the station as it came.</param>
    public void Discard(string id, string original)
    {
        if (FolderOf(id, original, orOwn: false) is not { } folder) return;
        if (Station != null && Station.Folder.Equals(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) CloseStation();
        try { platform.MoveToRecycleBin(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return; }       // it stays, and can be opened from the list
        settings.Projects = settings.Projects.Where(f => !f.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
        settings.Save();
        Projects = FindProjects();
    }

    [RelayCommand]
    private async Task AddFolder() { if (await platform.PickFolder("Open a station folder") is { } folder) await OpenStation(folder); }

    private bool CanCreate() => NewName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task Create()
    {
        if (dialog.IsOpen || !await MayClose()) return;
        StationProject project;
        try { project = StationProject.Create(projects, NewName); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await dialog.Tell("The station was not created", e.Message);
            return;
        }
        (NewName, IsNaming) = ("", false);
        await Show(project);
    }

    [RelayCommand]
    private async Task OpenFolder() { if (await platform.PickFolder("Open a station folder") is { } folder) await OpenStation(folder); }

    public async Task OpenStation(string folder)
    {
        if (dialog.IsOpen || !await MayClose()) return;
        folder = Path.GetFullPath(folder);
        (StationProject? project, string? problem) = await Task.Run(() => StationProject.Open(folder));
        if (project == null) await dialog.Tell("This station cannot be opened", problem!);
        else await Show(project);
    }

    private async Task Show(StationProject project)
    {
        // The station that was open makes way without the page going back to the list in between.
        if (Station is { } old)
        {
            old.Save();
            old.Dispose();
        }
        settings.Projects = [project.Folder, .. settings.Projects.Where(f => !f.Equals(project.Folder, StringComparison.OrdinalIgnoreCase)).Take(Remembered - 1)];
        settings.Save();
        var station = new StationEditor(this, project);
        Station = station;
        Projects = FindProjects();
        await station.Flush();
        _ = station.Measure();
    }

    public void CloseStation()
    {
        if (Station is not { } station) return;
        station.Save();
        station.Dispose();
        Station = null;
        Projects = FindProjects();
    }

    internal async Task<string?> PickPicture(string title) => (await platform.PickFiles(title, "Pictures", Pictures, several: false)).FirstOrDefault();

    /// <summary>Takes files that were dropped on the window: a station's folder, a picture, or sounds for the list that is shown.</summary>
    public async Task Drop(IReadOnlyList<string> files)
    {
        if (dialog.IsOpen) return;
        if (files.FirstOrDefault(Directory.Exists) is { } folder)
        {
            await OpenStation(folder);
            return;
        }
        if (Station is not { } station) return;
        static bool IsPicture(string file) => Pictures.Contains(Path.GetExtension(file).ToLowerInvariant());
        if (files.FirstOrDefault(IsPicture) is { } picture) await station.UsePicture(picture);
        await station.Add(station.Shown, files.Where(f => !IsPicture(f)).ToList());
    }

    internal async Task Build(StationEditor station)
    {
        if (dialog.IsOpen) return;
        Ffmpeg? ffmpeg = await GetFfmpeg();
        station.StopPlaying();
        await station.Flush();
        if (!station.IsSaved || !station.IsReady || dialog.IsOpen) return;

        string name = station.Name, title = $"Building {name}";
        using var stop = new CancellationTokenSource();
        bool finished = false;
        dialog.Wait(title, station.IsCopy ? "Putting the station together" : "Listening to every file, to even out the volume", 0, stop.Cancel);
        var progress = new Progress<BuildStep>(s =>
        {
            if (!finished) dialog.Wait(title, $"{s.Done} of {s.Total} sound files are ready", 100.0 * s.Done / s.Total, stop.Cancel);
        });
        BuildResult? result = null;
        string? problem = null;
        IReadOnlyList<string> notes = [];
        try
        {
            LoadResult source = await Task.Run(() => PackLoader.Load(station.Folder));
            if (source.Pack is not { } pack) throw new BuildException(source.Diagnostics.First(d => d.Severity == Severity.Error).Message);

            // A copy of a finished station in which nothing new has to be converted is built without ffmpeg.
            if (ffmpeg == null && await Task.Run(() => PackBuilder.NeedsFfmpeg(station.Folder, pack)))
            {
                dialog.Close();
                await NeedFfmpeg(station.IsCopy ? "A station with new or changed sounds" : "Building a station");
                return;
            }
            string output = Path.Combine(station.Folder, pack.Id + AcrolInfo.PackExtension);
            string version = typeof(PackBuilder).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            var builder = new PackBuilder(ffmpeg, version, ((IProgress<BuildStep>)progress).Report);
            result = await Task.Run(() => builder.BuildAsync(station.Folder, pack, output, stop.Token));

            // Only what the build brought to light. The station screen already shows the rest.
            var known = source.Diagnostics.Select(d => (d.Code, d.Path)).ToHashSet();
            notes = result.Check.Diagnostics.Where(d => !known.Contains((d.Code, d.Path))).Select(d => $"{d.Path}: {d.Message}").ToList();
            if (result.Check.HasErrors) problem = "The finished station has errors, so it was not written.";
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is BuildException or IOException or UnauthorizedAccessException) { problem = e.Message; }
        finished = true;
        dialog.Close();

        if (problem != null) await dialog.Ask("The station was not built", problem, "OK", null, warnings: notes);
        else if (result != null)
        {
            // A built station goes to the stations, where the list shows it and offers to update the game. What it replaces there is kept.
            if (notes.Count > 0) await dialog.Ask($"{name} is built", "It is in your stations.", "OK", null, warnings: notes);
            (station.HasUnbuiltChanges, station.IsBuilt) = (false, true);
            await add(result.File);
            if (station.IsCopy)
            {
                try { File.Delete(result.File); }       // it is in the stations now, and the copy can make it again
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
