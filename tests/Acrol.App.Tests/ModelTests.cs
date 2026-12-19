using Acrol.App.Backends;
using Acrol.App.ViewModels;

namespace Acrol.App.Tests;

public sealed class ModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-app-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeBackend _backend;
    private readonly FakePlatform _platform = new();
    private string Stations => Path.Combine(_root, "stations");
    private string Downloads => Path.Combine(_root, "downloads");
    private string SettingsFile => Path.Combine(_root, "settings", "app.json");

    public ModelTests()
    {
        Directory.CreateDirectory(_root);
        _backend = new FakeBackend(Stations);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private async Task<MainViewModel> Start()
    {
        var model = new MainViewModel([_backend], AppSettings.Load(SettingsFile), _platform, Path.Combine(_root, "projects"));
        await model.Refresh();
        return model;
    }

    /// <summary>Waits for the panel to ask something, checks it, and answers.</summary>
    private static async Task Answer(MainViewModel model, string title, bool yes)
    {
        for (int i = 0; i < 500 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
        Assert.Contains(title, model.Dialog.Title);
        (yes ? model.Dialog.AcceptCommand : model.Dialog.RefuseCommand).Execute(null);
        await Task.Delay(20);
    }

    [Fact]
    public async Task A_station_goes_from_a_download_into_the_game_and_out_again()
    {
        MainViewModel model = await Start();
        Assert.True(model.HasNoStations);
        Assert.False(model.CanUpdate);

        await model.Add([Packs.Write(Downloads, "one", "One FM")]);
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal(("One FM", "To add", "1 song"), (row.Name, row.StateText, row.Details));
        Assert.True(File.Exists(Path.Combine(Stations, "one.radiopack")));
        Assert.Equal("1 station to add to the game. You confirm first.", model.Summary);
        Assert.Empty(_backend.Runs);

        Task update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "Update Fake Game?", yes: false);
        await update;
        Assert.Empty(_backend.InGame);
        Assert.False(model.Dialog.IsOpen);

        update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "Update Fake Game?", yes: true);
        await Answer(model, "up to date", yes: true);
        await update;
        Assert.Equal("The game is up to date.", model.Summary);
        Assert.False(model.CanUpdate);
        Assert.Contains("Started.", model.Log);

        Task remove = Assert.Single(model.Stations).RemoveCommand.ExecuteAsync(null);
        await Answer(model, "Remove One FM?", yes: true);
        await remove;
        Assert.Equal("To remove", Assert.Single(model.Stations).StateText);
        Assert.Equal("Take ACROL out of the game", model.UpdateText);       // sync refuses to run without stations

        update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "Take ACROL out", yes: true);
        await Answer(model, "out of Fake Game", yes: true);
        await update;
        Assert.Equal("uninstall", _backend.Runs[^1].Command);
        Assert.True(model.HasNoStations);
        Assert.False(model.IsInstalled);
    }

    [Fact]
    public async Task Files_that_are_no_station_are_refused()
    {
        MainViewModel model = await Start();
        string text = Path.Combine(_root, "song.mp3"), damaged = Path.Combine(_root, "damaged.radiopack");
        File.WriteAllText(text, "x");
        File.WriteAllText(damaged, "x");
        foreach (string file in new[] { text, damaged, Packs.Write(Downloads, "raw", "Raw", built: false), Path.Combine(_root, "gone.radiopack") })
        {
            Task add = model.Add([file]);
            await Answer(model, Path.GetFileName(file) + " cannot be added", yes: true);
            await add;
        }
        Assert.True(model.HasNoStations);
        Assert.False(Directory.Exists(Stations));
    }

    [Fact]
    public async Task The_same_station_is_replaced_only_after_a_yes()
    {
        MainViewModel model = await Start();
        await model.Add([Packs.Write(Downloads, "one", "Old name")]);
        string update = Packs.Write(Downloads, "one", "New name", file: "one-v2");
        foreach (bool yes in new[] { false, true })
        {
            Task add = model.Add([update]);
            await Answer(model, "Replace Old name?", yes);
            await add;
            Assert.Equal(yes ? "New name" : "Old name", Assert.Single(model.Stations).Name);
        }
        // Another station that happens to have the same file name must not replace it.
        await model.Add([Packs.Write(Path.Combine(Downloads, "other"), "two", "Two", file: "one")]);
        Assert.Equal(2, model.Stations.Count);
        Assert.Empty(Directory.GetFiles(Stations, "*.partial"));
    }

    /// <summary>The window looks at the game again whenever it gets the focus back, also from the panel that picks files.</summary>
    [Fact]
    public async Task What_the_player_does_is_not_lost_while_the_game_is_looked_at()
    {
        MainViewModel model = await Start();
        _backend.Delay = TimeSpan.FromMilliseconds(300);

        _platform.Packs.Add(Packs.Write(Downloads, "one", "One FM"));
        Task look = model.Refresh();
        await model.AddStationCommand.ExecuteAsync(null);
        Assert.Equal("One FM", Assert.Single(model.Stations).Name);
        await look;

        look = model.Refresh();
        await model.Drop([Packs.Write(Downloads, "two", "Two FM")]);
        Assert.Equal(2, model.Stations.Count);
        await look;

        look = model.Refresh();
        _platform.Choice = @"D:\Other";
        await model.Checks[0].ChooseCommand.ExecuteAsync(null);
        Assert.Equal(@"D:\Other", _backend.LastOptions["--game"]);
        await look;

        look = model.Refresh();
        Task remove = model.Stations[0].RemoveCommand.ExecuteAsync(null);
        await Answer(model, "Remove", yes: true);
        await remove;
        Assert.Single(model.Stations);
        await look;

        look = model.Refresh();
        Task update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "Update Fake Game?", yes: true);
        await Answer(model, "up to date", yes: true);
        await update;
        Assert.Single(_backend.InGame);
        await look;
    }

    [Fact]
    public async Task A_protected_game_is_explained_before_windows_asks()
    {
        Packs.Write(Stations, "one", "One");
        MainViewModel model = await Start();
        _backend.WindowsAllows = false;
        Task update = model.UpdateCommand.ExecuteAsync(null);
        for (int i = 0; i < 500 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
        Assert.True(model.Dialog.NeedsPermission);
        Assert.Contains("Windows will ask for your permission", Assert.Single(model.Dialog.Notes));
        Assert.Equal(("The game's own files are not touched.", "1 file will be written", false), (model.Dialog.Text, model.Dialog.ChangesTitle, model.Dialog.ShowsChanges));
        await Answer(model, "Update Fake Game?", yes: true);
        for (int i = 0; i < 500 && model.Dialog.IsWaiting; i++) await Task.Delay(10);
        Assert.False(model.Dialog.NeedsPermission);
        Assert.Contains("nothing was changed", model.Dialog.Text);
        await Answer(model, "did not work", yes: true);
        await update;
        Assert.Empty(_backend.InGame);
    }

    [Fact]
    public async Task A_pack_that_cannot_be_used_blocks_the_update_and_can_be_removed()
    {
        Packs.Write(Stations, "one", "One");
        File.WriteAllText(Path.Combine(Stations, "bad.radiopack"), "x");
        MainViewModel model = await Start();
        Assert.False(model.CanUpdate);
        StationRow bad = model.Stations.Single(s => s.IsBroken);
        Task remove = bad.RemoveCommand.ExecuteAsync(null);
        await Answer(model, "Remove bad.radiopack?", yes: true);
        await remove;
        Assert.True(model.CanUpdate);
    }

    [Fact]
    public async Task Setup_is_shown_until_it_is_complete()
    {
        _backend.GameFound = _backend.LoaderFound = false;
        MainViewModel model = await Start();
        Assert.Equal(Page.Setup, model.Page);
        Assert.False(model.CanUpdate);

        _platform.Choice = @"D:\Game";
        _backend.GameFound = true;
        await model.Checks[0].ChooseCommand.ExecuteAsync(null);
        Assert.Equal(@"D:\Game", _backend.LastOptions["--game"]);

        model.Checks[1].Links[0].Command.Execute(null);
        Assert.Equal("https://example.org/loader", Assert.Single(_platform.Opened));
        _backend.LoaderFound = true;
        await model.Refresh();
        Assert.True(model.SetupIncomplete);
        model.Checks[2].Ticked = true;
        Assert.False(model.SetupIncomplete);

        MainViewModel again = await Start();        // both are remembered
        Assert.Equal((Page.Stations, false), (again.Page, again.SetupIncomplete));
        Assert.Equal(@"D:\Game", _backend.LastOptions["--game"]);
    }

    [Fact]
    public async Task A_problem_is_solved_with_the_option_the_backend_names()
    {
        Packs.Write(Stations, "one", "One");
        _backend.InGame["one"] = "One";
        _backend.Problem = new SetupProblem("outdated-copy", "The copy is outdated.", "--replace-copy");
        MainViewModel model = await Start();
        Assert.Equal("The copy is outdated.", model.Problem);
        Assert.True(model.CanUpdate);
        Task update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "Update Fake Game?", yes: true);
        await Answer(model, "up to date", yes: true);
        await update;
        Assert.True(_backend.Runs[0].Options.ContainsKey("--replace-copy"));
        Assert.Null(model.Problem);
        Assert.DoesNotContain("--replace-copy", File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile) : "");
    }

    [Fact]
    public async Task Errors_are_explained_and_logged()
    {
        Packs.Write(Stations, "one", "One");
        MainViewModel model = await Start();
        _backend.Failure = new BackendException("The game is running.", "game-running");
        Task update = model.UpdateCommand.ExecuteAsync(null);
        await Answer(model, "That did not work", yes: true);
        await update;
        Assert.Contains("The game is running.", model.Log);
        Assert.True(model.IsIdle);

        _backend.Error = "Something is damaged.";
        await model.Refresh();
        Assert.Equal("Something is damaged.", model.Failure);
        Assert.Empty(model.Stations);
        _backend.Error = null;
        await model.Refresh();
        Assert.Null(model.Failure);
        Assert.Single(model.Stations);

        var alone = new MainViewModel([], AppSettings.Load(SettingsFile), _platform, Path.Combine(_root, "projects"));
        await alone.Refresh();
        Assert.NotNull(alone.Failure);
    }

    [Fact]
    public async Task The_window_may_not_close_while_the_game_is_changed()
    {
        Packs.Write(Stations, "one", "One");
        MainViewModel model = await Start();
        bool during = false;
        _backend.WhileChanging = () => { during = model.IsChangingGame; return Task.CompletedTask; };
        Task update = model.UpdateCommand.ExecuteAsync(null);
        Assert.False(model.IsChangingGame);
        await Answer(model, "Update Fake Game?", yes: true);
        await Answer(model, "up to date", yes: true);
        await update;
        Assert.True(during);
        Assert.False(model.IsChangingGame);
    }

    [Fact]
    public void Damaged_settings_are_ignored()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        foreach (string text in new[] { "{", "null", """{ "options": null, "ticked": null }""", """{ "options": { "x": null } }""" })
        {
            File.WriteAllText(SettingsFile, text);
            AppSettings settings = AppSettings.Load(SettingsFile);
            Assert.Empty(settings.For("x"));
            Assert.Empty(settings.Ticked);
        }
    }
}
