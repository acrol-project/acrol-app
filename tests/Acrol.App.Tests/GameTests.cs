using Acrol.App.Backends;
using Acrol.App.ViewModels;

namespace Acrol.App.Tests;

/// <summary>One app for several games.</summary>
public sealed class GameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-app-games-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlatform _platform = new();
    private readonly FakeBackend _backend;
    private string Stations => Path.Combine(_root, "stations");
    private string SettingsFile => Path.Combine(_root, "app.json");

    public GameTests()
    {
        Directory.CreateDirectory(Stations);
        _backend = new FakeBackend(Stations) { GameList = [new("first", "First Game", @"C:\First"), new("second", "Second Game", @"C:\Second")] };
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private async Task<MainViewModel> Start()
    {
        var model = new MainViewModel([_backend], AppSettings.Load(SettingsFile), _platform, Path.Combine(_root, "projects"));
        await model.Refresh();
        return model;
    }

    private static async Task Switch(MainViewModel model, string name)
    {
        model.Game = model.Games.Single(g => g.Name == name);
        for (int i = 0; i < 500 && (model.IsReading || model.GameName != name); i++) await Task.Delay(10);
        Assert.Equal(name, model.GameName);
    }

    private static async Task Update(MainViewModel model, string expected)
    {
        Task update = model.UpdateCommand.ExecuteAsync(null);
        for (int answers = 0; answers < 2; answers++)
        {
            for (int i = 0; i < 500 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
            if (answers == 0) Assert.Equal($"Update {model.GameName}?", model.Dialog.Title);
            else Assert.Contains(expected, model.Dialog.Text);
            model.Dialog.AcceptCommand.Execute(null);
            await Task.Delay(20);
        }
        await update;
    }

    [Fact]
    public async Task Each_game_is_updated_by_itself_with_the_same_stations()
    {
        Packs.Write(Stations, "one", "One FM");
        MainViewModel model = await Start();
        Assert.True(model.HasSeveralGames);
        Assert.Equal("First Game", model.Game!.Name);
        await Update(model, "Start it in Story Mode");
        Assert.DoesNotContain("Second Game", model.Dialog.Text);        // it never had ACROL, so there is nothing to remind of
        Assert.Equal("first", _backend.Runs.Single().Options["--edition"]);

        await Switch(model, "Second Game");
        Assert.Equal("To add", Assert.Single(model.Stations).StateText);
        await Update(model, "Start it in Story Mode");
        Assert.Equal("second", _backend.Runs.Last().Options["--edition"]);

        Packs.Write(Stations, "two", "Two FM");
        await model.Refresh();
        await Update(model, "Still with the old stations: First Game.");
        Assert.Single(_backend.In("first"));
        Assert.Equal(2, _backend.In("second").Count);

        model = await Start();
        Assert.Equal("Second Game", model.GameName);                    // the one used last
    }

    [Fact]
    public async Task Only_games_on_this_computer_are_offered_and_others_can_be_pointed_to()
    {
        _backend.GameList = [new("first", "First Game", null), new("second", "Second Game", @"C:\Second")];
        MainViewModel model = await Start();
        Assert.Equal("Second Game", model.Game!.Name);
        Assert.False(model.HasSeveralGames);
        MissingGameRow missing = Assert.Single(model.MissingGames);
        Assert.Contains("First Game", missing.Text);

        _platform.Choice = null;
        await missing.ChooseCommand.ExecuteAsync(null);
        Assert.Equal("Second Game", model.GameName);

        _platform.Choice = @"D:\First";
        await missing.ChooseCommand.ExecuteAsync(null);
        Assert.Equal("First Game", model.GameName);
        Assert.Equal((@"D:\First", "first"), (_backend.LastOptions["--game"], _backend.LastOptions["--edition"]));
        Assert.Equal(2, model.Games.Count);
        Assert.Empty(model.MissingGames);
        await Switch(model, "Second Game");
        Assert.False(_backend.LastOptions.ContainsKey("--game"));
    }

    [Fact]
    public async Task Without_any_game_the_first_one_is_shown()
    {
        _backend.GameFound = false;
        _backend.GameList = [.. _backend.GameList.Select(g => g with { Folder = null })];
        MainViewModel model = await Start();
        Assert.Equal("First Game", model.GameName);
        Assert.Equal(Page.Setup, model.Page);
        Assert.Contains("Second Game", Assert.Single(model.MissingGames).Text);
    }

    [Fact]
    public async Task Some_choices_hold_for_every_game()
    {
        MainViewModel model = await Start();
        _platform.Choice = @"C:\tool.exe";
        await model.Checks.Single(c => c.Title == "Tool").ChooseCommand.ExecuteAsync(null);
        _platform.Choice = @"D:\Songs";
        await model.ChooseStationsFolderCommand.ExecuteAsync(null);
        model.Checks.Single(c => c.CanTick).Ticked = true;

        await Switch(model, "Second Game");
        Assert.Equal((@"C:\tool.exe", @"D:\Songs"), (_backend.LastOptions["--tool"], _backend.LastOptions["--stations"]));
        Assert.False(model.Checks.Single(c => c.CanTick).Ticked);       // turned off for one game says nothing about another
    }

    [Fact]
    public async Task Settings_of_version_0_2_are_kept()
    {
        File.WriteAllText(SettingsFile, """
            { "backend": null, "options": { "acrol-fake": { "--game": "D:\\Mine", "--stations": "D:\\Songs" } }, "ticked": [ "acrol-fake/cheat" ] }
            """);
        MainViewModel model = await Start();
        Assert.Equal((@"D:\Mine", @"D:\Songs"), (_backend.LastOptions["--game"], _backend.LastOptions["--stations"]));
        Assert.True(model.Checks.Single(c => c.CanTick).Ticked);
        await Switch(model, "Second Game");
        Assert.False(_backend.LastOptions.ContainsKey("--game"));
        Assert.Equal(@"D:\Songs", _backend.LastOptions["--stations"]);
        Assert.DoesNotContain("\"acrol-fake\"", File.ReadAllText(SettingsFile));
    }
}
