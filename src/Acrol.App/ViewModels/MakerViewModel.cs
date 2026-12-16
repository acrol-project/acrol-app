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
    [NotifyPropertyChangedFor(nameof(CanWork))]
    private string? _ffmpegProblem;

    public bool CanWork => FfmpegProblem == null;
    public string ProjectsFolder => projects;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListShown))]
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
        string? program = settings.Ffmpeg is { } chosen && File.Exists(chosen) ? chosen : Ffmpeg.Locate();
        try
        {
            if (program == null) throw new BuildException("The station maker needs ffmpeg, a free program that reads and writes sound files. You do not need it to play stations.");
            _ffmpeg = await Ffmpeg.FindAsync(program, CancellationToken.None);
            FfmpegProblem = null;
        }
        catch (BuildException e) { FfmpegProblem = e.Message; }
        return _ffmpeg;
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

    private List<ProjectRow> FindProjects()
    {
        IEnumerable<string> here = [];
        try { if (Directory.Exists(projects)) here = Directory.GetDirectories(projects); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return settings.Projects.ToList().Concat(here).DistinctBy(f => f.TrimEnd('\\', '/').ToUpperInvariant())
            .Select(f => (Folder: f, Name: StationProject.NameIn(f))).Where(p => p.Name != null)
            .Select(p => new ProjectRow(p.Name!, p.Folder, new AsyncRelayCommand(() => OpenStation(p.Folder)))).ToList();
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
        if (dialog.IsOpen || await GetFfmpeg() is not { } ffmpeg) return;
        station.StopPlaying();
        await station.Flush();
        if (!station.IsSaved || !station.IsReady || dialog.IsOpen) return;

        string name = station.Name, title = $"Building {name}";
        using var stop = new CancellationTokenSource();
        bool finished = false;
        dialog.Wait(title, "Listening to every file, to even out the volume", 0, stop.Cancel);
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
        else if (result != null && await dialog.Ask($"{name} is ready", $"It is one file that you can play and share:\n{result.File}\n\nPut it in your stations now?", "Add to my stations", "Not now", warnings: notes)) await add(result.File);
    }
}
