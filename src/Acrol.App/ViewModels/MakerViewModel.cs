using System.Reflection;
using Acrol.App.Making;
using Acrol.Authoring;
using Acrol.Core;
using Acrol.Core.Packs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>A station that was made here before.</summary>
public sealed record ProjectRow(string Name, string Folder, IAsyncRelayCommand OpenCommand);

/// <summary>The station maker: the list of stations being made, and the one that is open.</summary>
/// <param name="projects">Where new stations go.</param>
/// <param name="add">Puts a finished station into the stations folder.</param>
public sealed partial class MakerViewModel(IPlatform platform, Dialog dialog, AppSettings settings, string projects, Func<string, Task> add) : ObservableObject
{
    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];
    private const int Remembered = 20;

    public Dialog Dialog => dialog;
    internal IPlatform Platform => platform;
    private Ffmpeg? _ffmpeg;

    /// <summary>Why ffmpeg cannot be used, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanWork), nameof(FfmpegText))]
    private string? _ffmpegProblem;

    public bool CanWork => FfmpegProblem == null;

    /// <summary>What the page says about a missing ffmpeg. A station that is open can still be changed in the ways that convert nothing.</summary>
    public string? FfmpegText => FfmpegProblem == null || Station == null ? FfmpegProblem
        : FfmpegProblem + " Without it you can still take things out of this station, rename it and change its picture.";

    /// <summary>Looks for ffmpeg on this computer. Tests replace it.</summary>
    internal Func<string?> LocateFfmpeg { get; set; } = Ffmpeg.Locate;
    public string ProjectsFolder => projects;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListShown), nameof(FfmpegText))]
    private StationEditor? _station;

    public bool IsListShown => Station == null;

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
            if (program == null) throw new BuildException("The station maker needs ffmpeg, a free program that reads and writes sound files. You do not need it to play stations.");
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
        if (ffmpeg == null && !dialog.IsOpen) await dialog.Tell($"{what} needs ffmpeg", FfmpegProblem + "\n\nThe top of this page has the buttons to get it.");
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
        KnownFolders().Select(f => (Folder: f, Name: StationProject.NameIn(f))).Where(p => p.Name != null)
            .Select(p => new ProjectRow(p.Name!, p.Folder, new AsyncRelayCommand(() => OpenStation(p.Folder)))).ToList();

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
            dialog.Wait($"Opening {pack.Name}", "Making a copy to change. Your station stays as it is until you put the copy in its place.", 0);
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

    private bool CanCreate() => NewName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task Create()
    {
        if (dialog.IsOpen) return;
        StationProject project;
        try { project = StationProject.Create(projects, NewName); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await dialog.Tell("The station was not created", e.Message);
            return;
        }
        NewName = "";
        await Show(project);
    }

    [RelayCommand]
    private async Task OpenFolder() { if (await platform.PickFolder("Open a station folder") is { } folder) await OpenStation(folder); }

    public async Task OpenStation(string folder)
    {
        if (dialog.IsOpen) return;
        folder = Path.GetFullPath(folder);
        (StationProject? project, string? problem) = await Task.Run(() => StationProject.Open(folder));
        if (project == null) await dialog.Tell("This station cannot be opened", problem!);
        else await Show(project);
    }

    private async Task Show(StationProject project)
    {
        CloseStation();
        settings.Projects = [project.Folder, .. settings.Projects.Where(f => !f.Equals(project.Folder, StringComparison.OrdinalIgnoreCase)).Take(Remembered - 1)];
        settings.Save();
        var station = new StationEditor(this, project);
        Station = station;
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
        else if (result != null && station.IsCopy)
        {
            // It was opened from the stations, and goes back there. What it replaces is kept, so nothing is asked.
            if (notes.Count > 0) await dialog.Ask($"{name} is ready", "It takes the place of the station in your stations.", "OK", null, warnings: notes);
            await add(result.File);
            try { File.Delete(result.File); }       // it is in the stations now, and the copy can make it again
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        else if (result != null && await dialog.Ask($"{name} is ready", $"It is one file that you can play and share:\n{result.File}\n\nPut it in your stations now?", "Add to my stations", "Not now", warnings: notes)) await add(result.File);
    }
}
