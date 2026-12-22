using Acrol.App.Design;
using Acrol.App.ViewModels;

namespace Acrol.App.Tests;

/// <summary>Finding your way: where you are, the way back, and the one list that every station is in.</summary>
public sealed class ShellTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-app-shell-" + Guid.NewGuid().ToString("N"));
    private readonly FakeBackend _backend;
    private readonly FakePlatform _platform = new();
    private string Stations => Path.Combine(_root, "stations");
    private string Projects => Path.Combine(_root, "projects");
    private string SettingsFile => Path.Combine(_root, "app.json");

    public ShellTests()
    {
        Directory.CreateDirectory(_root);
        _backend = new FakeBackend(Stations);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private async Task<MainViewModel> Start()
    {
        var model = new MainViewModel([_backend], AppSettings.Load(SettingsFile), _platform, Projects);
        model.Maker.LocateFfmpeg = () => null;
        await model.Refresh();
        await model.Maker.Look();
        return model;
    }

    private static async Task<StationEditor> Create(MainViewModel model, string name)
    {
        model.Maker.StartNamingCommand.Execute(null);
        model.Maker.NewName = name;
        await model.Maker.CreateCommand.ExecuteAsync(null);
        Assert.False(model.Maker.IsNaming);
        return model.Maker.Station!;
    }

    private static async Task Answer(MainViewModel model, string title, bool yes)
    {
        for (int i = 0; i < 500 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
        Assert.Contains(title, model.Dialog.Title);
        (yes ? model.Dialog.AcceptCommand : model.Dialog.RefuseCommand).Execute(null);
    }

    [Fact]
    public async Task Back_goes_to_where_you_were()
    {
        MainViewModel model = await Start();
        Assert.Equal((Page.Setup, true), (model.Page, model.CanGoBack));        // something is left to set up, so the app opened there
        model.GoToCommand.Execute(Page.Setup);          // going where you are is no step
        model.GoToCommand.Execute(Page.Settings);
        model.GoToCommand.Execute(Page.Editor);         // no station is open: the list instead
        Assert.Equal((Page.Stations, true, true), (model.Page, model.InStations, model.CanGoBack));
        model.BackCommand.Execute(null);
        Assert.True(model.OnSettings);
        model.BackCommand.Execute(null);
        Assert.True(model.OnSetup);
        model.BackCommand.Execute(null);
        Assert.Equal((Page.Stations, false), (model.Page, model.CanGoBack));
        model.BackCommand.Execute(null);                // nowhere left to go back to
        Assert.True(model.OnStations);
    }

    [Fact]
    public async Task An_open_station_is_one_level_below_the_stations()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Mine FM");
        Assert.Equal((Page.Editor, true, false), (model.Page, model.InStations, model.OnStations));
        model.GoToCommand.Execute(Page.Settings);       // it stays open while you look elsewhere
        Assert.Same(station, model.Maker.Station);
        model.BackCommand.Execute(null);
        Assert.True(model.OnEditor);

        model.UpCommand.Execute(null);                  // the list closes it
        Assert.Equal((Page.Stations, null), (model.Page, model.Maker.Station));
        Assert.Null(model.Toasts.Current);              // it cannot be built yet, so there is nothing to remind of
        model.BackCommand.Execute(null);                // a station that was closed is not gone back to
        Assert.True(model.OnSetup);
    }

    [Fact]
    public async Task A_station_being_made_is_in_the_list_as_a_draft()
    {
        MainViewModel model = await Start();
        Assert.True(model.IsEmpty);
        StationEditor station = await Create(model, "Mine FM");
        Assert.False(model.IsEmpty);
        StationRow draft = Assert.Single(model.Rows);
        Assert.Equal(("Mine FM", "Draft", Tone.Neutral, true, true, true), (draft.Name, draft.StateText, draft.Tone, draft.IsDraft, draft.CanEdit, draft.CanRemove));
        Assert.True(model.Maker.Owns(station.Folder));
        model.UpCommand.Execute(null);

        // The row opens it, and its menu shows where it is.
        await draft.EditCommand!.ExecuteAsync(null);
        Assert.Equal((Page.Editor, station.Folder), (model.Page, model.Maker.Station!.Folder));
        draft.ShowCommand!.Execute(null);
        Assert.Equal([station.Folder], _platform.Opened);

        // Removing asks first. A folder that ACROL made goes to the Recycle Bin.
        Task remove = draft.RemoveCommand.ExecuteAsync(null);
        await Answer(model, "Remove Mine FM?", yes: false);
        await remove;
        Assert.Single(model.Drafts);
        remove = draft.RemoveCommand.ExecuteAsync(null);
        await Answer(model, "Remove Mine FM?", yes: true);
        await remove;
        Assert.Equal((true, Page.Stations, null), (model.IsEmpty, model.Page, model.Maker.Station));
        Assert.Equal([station.Folder], _platform.Recycled);
    }

    [Fact]
    public async Task A_folder_of_the_players_own_is_forgotten_not_removed()
    {
        MainViewModel model = await Start();
        string folder = Path.Combine(_root, "elsewhere", "by-hand");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "station.json"), """{ "specVersion": "1.0", "id": "by-hand", "name": "By Hand", "tracks": [] }""");
        _platform.Choice = folder;
        await model.Maker.AddFolderCommand.ExecuteAsync(null);
        Assert.Equal((Page.Editor, false), (model.Page, model.Maker.Owns(folder)));
        model.UpCommand.Execute(null);

        StationRow draft = Assert.Single(model.Drafts);
        Task remove = draft.RemoveCommand.ExecuteAsync(null);
        for (int i = 0; i < 500 && !model.Dialog.IsOpen; i++) await Task.Delay(10);
        Assert.Contains("The folder itself stays", model.Dialog.Text);
        Assert.False(model.Dialog.IsDanger);
        model.Dialog.AcceptCommand.Execute(null);
        await remove;
        Assert.Empty(model.Drafts);
        Assert.Empty(_platform.Recycled);
        Assert.True(File.Exists(Path.Combine(folder, "station.json")));
    }

    [Fact]
    public async Task The_editor_says_what_is_left_and_where()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Mine FM");
        await station.Flush();
        Assert.Equal(["Identity", "Songs", "Host clips", "Jingles", "Adverts", "Options"], station.Sections.Select(s => s.Label));
        Assert.Equal([null, "0", "0", "0", "0", null], station.Sections.Select(s => s.Count));
        Assert.Equal((station.Identity, true, false, false), (station.Current, station.OnIdentity, station.OnList, station.CanBuild));

        // The first thing to do first, each with the part where it is done.
        Assert.Equal([("Choose a picture for the logo.", station.Identity), ("Add a song.", station.Songs)], station.Steps.Select(s => (s.Text, s.Section)));
        Assert.Equal((true, "and 1 more"), (station.HasNext, station.MoreSteps));
        Assert.Equal([SectionMark.Problem, SectionMark.Problem, SectionMark.None, SectionMark.None, SectionMark.None, SectionMark.None], station.Sections.Select(s => s.Mark));

        station.ShowSectionCommand.Execute(station.Jingles);
        Assert.Equal((station.Lists[2], true, false, "No jingles yet"), (station.Shown, station.OnList, station.Jingles.List!.HasRows, station.Shown.EmptyTitle));
        Assert.Equal([false, false, false, true, false, false], station.Sections.Select(s => s.IsCurrent));
        station.GoToNextCommand.Execute(null);
        Assert.True(station.OnIdentity);
        station.ShowSectionCommand.Execute(station.Options);
        Assert.True(station.OnOptions);
    }

    [Fact]
    public async Task Light_or_dark_is_remembered()
    {
        MainViewModel model = await Start();
        Assert.Equal((0, null), (model.Theme, _platform.Theme));
        model.Theme = 2;
        Assert.Equal("dark", _platform.Theme);
        Assert.Equal("dark", AppSettings.Load(SettingsFile).Theme);

        model = await Start();
        Assert.Equal((2, "dark"), (model.Theme, _platform.Theme));       // from the start
        model.Theme = 0;
        Assert.Equal((null, null), (_platform.Theme, AppSettings.Load(SettingsFile).Theme));
    }

    [Fact]
    public async Task The_accent_colour_is_remembered()
    {
        MainViewModel model = await Start();
        Assert.Equal((0, null), (model.Accent, _platform.Accent));       // the colour of Windows, asked for at the start
        Assert.Equal(["Same as Windows", "Violet", "Blue", "Teal", "Green", "Pink"], model.Accents);
        model.Accent = 3;
        Assert.Equal(("teal", "teal"), (_platform.Accent, AppSettings.Load(SettingsFile).Accent));

        model = await Start();
        Assert.Equal((3, "teal"), (model.Accent, _platform.Accent));
        model.Accent = 0;
        Assert.Equal((null, null), (_platform.Accent, AppSettings.Load(SettingsFile).Accent));
    }

    [Fact]
    public async Task What_is_left_of_the_setup_is_counted_and_unfolded()
    {
        _backend.LoaderFound = false;
        MainViewModel model = await Start();
        Assert.Equal(("2 of 4 ready", "Setup has 2 steps left.", "Story Mode only"), (model.SetupProgress, model.SetupLeft, model.WarningShort));
        Assert.Equal([false, true, true, false], model.Checks.Select(c => c.IsExpanded));
        CheckRow done = model.Checks[0];
        done.ToggleCommand.Execute(null);
        Assert.True(done.IsExpanded);
    }
}
