using Acrol.App.ViewModels;
using Acrol.Authoring;
using Acrol.Core.Model;
using Acrol.Core.Packs;
using SkiaSharp;
using Page = Acrol.App.ViewModels.Page;

namespace Acrol.App.Tests;

/// <summary>A station that came as a file is opened from the stations, changed, and put back in its place.</summary>
public sealed class EditTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-edit-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlatform _platform = new();
    private readonly FakeBackend _backend;
    private string Stations => Path.Combine(_root, "stations");
    private string Projects => Path.Combine(_root, "projects");
    private string Downloads => Path.Combine(_root, "downloads");
    private string Music => Path.Combine(_root, "music");
    private string InStations => Path.Combine(Stations, "night-fm.radiopack");
    private string Kept => Path.Combine(Stations, "originals", "night-fm.radiopack");
    private string Copy => Path.Combine(Projects, "night-fm");

    public EditTests()
    {
        Directory.CreateDirectory(_root);
        _backend = new FakeBackend(Stations);
    }

    public void Dispose()
    {
        for (int i = 0; ; i++)
            try { Directory.Delete(_root, recursive: true); return; }
            catch (IOException) when (i < 50) { Thread.Sleep(50); }      // the app may still be checking the last change
    }

    /// <summary>Starts the app with "Night FM" in the stations, as someone else made it.</summary>
    /// <param name="ffmpeg">Whether this computer has ffmpeg, as far as the app can tell.</param>
    private async Task<(MainViewModel Model, string Download)> Start(bool ffmpeg = false)
    {
        var model = new MainViewModel([_backend], AppSettings.Load(Path.Combine(_root, "app.json")), _platform, Projects);
        if (!ffmpeg) model.Maker.LocateFfmpeg = () => null;
        await model.Refresh();
        await model.Maker.Look();
        Assert.Equal(ffmpeg, model.Maker.CanWork);
        string download = await Packs.Finished(Downloads, "night-fm", "Night FM");
        await model.Add([download]);
        return (model, download);
    }

    private static async Task<StationEditor> Edit(MainViewModel model)
    {
        await Assert.Single(model.Stations).EditCommand!.ExecuteAsync(null);
        Assert.Equal(Page.Editor, model.Page);
        Assert.False(model.Dialog.IsOpen);
        return model.Maker.Station!;
    }

    /// <summary>Changes the name, and puts the station back.</summary>
    private static async Task<StationEditor> Rename(MainViewModel model, string name)
    {
        StationEditor station = await Edit(model);
        station.Name = name;
        await PutBack(model, station);
        return station;
    }

    private static async Task PutBack(MainViewModel model, StationEditor station)
    {
        await station.BuildCommand.ExecuteAsync(null);
        Assert.False(model.Dialog.IsOpen, model.Dialog.Title + "\n" + model.Dialog.Text);
        Assert.Equal((Page.Editor, true, false), (model.Page, station.IsBuilt, station.CanBuild));        // it stays open, and its page offers to update the game
        model.UpCommand.Execute(null);
        Assert.Equal((Page.Stations, null), (model.Page, model.Maker.Station));
    }

    private static async Task<string> Answer(MainViewModel model, string title, bool yes)
    {
        for (int i = 0; i < 3000 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
        Assert.Contains(title, model.Dialog.Title);
        string text = string.Join("\n", [model.Dialog.Text, .. model.Dialog.Warnings]);
        (yes ? model.Dialog.AcceptCommand : model.Dialog.RefuseCommand).Execute(null);
        return text;
    }

    private static string Hash(string pack) => PackLoader.Load(pack).Pack!.Build!.ContentHash;

    [Fact]
    public async Task A_station_from_someone_else_is_changed_without_ffmpeg_and_takes_its_own_place()
    {
        (MainViewModel model, string download) = await Start();
        byte[] original = File.ReadAllBytes(InStations);
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal((true, false, "3 songs, 1 host clip, 1 jingle, 2 adverts"), (row.CanEdit, row.CanRestore, row.Details));

        StationEditor station = await Edit(model);
        Assert.Equal(Copy, station.Folder);
        Assert.True(station.IsCopy);
        Assert.True(station.IsReady, string.Join("\n", station.Problems));
        Assert.Equal(["0:04", "1:04", "0:04"], station.Lists[0].Rows.Select(r => r.LengthText));      // known without listening
        Assert.StartsWith("3 songs, 1:12", station.Summary);
        Assert.True(station.HasLogo);      // that it shows is seen in the tests of the window: a picture is only drawn while the app runs
        Assert.Contains("The rest works without it", model.Maker.FfmpegText);
        Assert.Equal(original, File.ReadAllBytes(InStations));       // only looking changes nothing

        // One song less, no adverts of any kind, no host, another name and another picture.
        station.Lists[0].Rows[1].RemoveCommand.Execute(null);
        Assert.False(station.CanRemoveAll);         // not for songs
        station.ShowListCommand.Execute(station.Lists[3]);
        Assert.True(station.CanRemoveAll);
        station.RemoveAllCommand.Execute(null);
        Assert.Equal(("All adverts removed", "Undo"), (model.Toasts.Current!.Text, model.Toasts.Current.ActionText));
        Assert.Equal(("Adverts (0)", false), (station.Lists[3].Header, station.CanRemoveAll));
        station.Lists[1].Rows[0].RemoveCommand.Execute(null);
        station.GameAds = false;
        station.Name = "Night FM, my way";
        await station.UsePicture(Samples.Picture(Music, "cover.jpg", 700, 500, SKColors.Navy, SKColors.Gold));
        await station.Flush();
        Assert.True(station.IsReady, string.Join("\n", station.Problems));

        await PutBack(model, station);
        row = Assert.Single(model.Stations);
        Assert.Equal(("Night FM, my way", "2 songs, 1 jingle", true, true), (row.Name, row.Details, row.IsEdited, row.CanRestore));
        Assert.Equal([InStations], Directory.GetFiles(Stations, "*.radiopack"));
        Assert.Equal(original, File.ReadAllBytes(Kept));
        Assert.Equal(original, File.ReadAllBytes(download));

        // The same station for the game, with what was asked for and nothing else changed.
        StationPack pack = PackLoader.Load(InStations).Pack!;
        Assert.Equal(("night-fm", "Night FM, my way", "1.0.0"), (pack.Id, pack.Name, pack.Version));
        Assert.Equal(["one", "three"], pack.Tracks.Select(t => t.Id));
        Assert.Equal((0, 0, 0, 1), (pack.Ads.Count, pack.Segments.Count, pack.Hosts.Count, pack.Idents.Count));
        Assert.Equal((false, true), (pack.GameContent.Ads, pack.GameContent.News));
        Assert.Equal((500, 4000, -16.1, -1.5), (pack.Tracks[0].IntroEndMs, pack.Tracks[0].DurationMs, pack.Tracks[0].LoudnessLufs, pack.Tracks[0].TruePeakDb));
        Assert.Equal(Hash(download), PackUnpacker.EditOf(InStations));

        // Every sound that is still there is the same file, byte for byte.
        Dictionary<string, byte[]> before = Packs.Entries(download), after = Packs.Entries(InStations);
        Assert.Equal(["audio/ident-jingle.ogg", "audio/track-one.ogg", "audio/track-three.ogg", "logo-mono.png", "logo-small.png", "logo.png", "station.json"], after.Keys.Order());
        foreach (string sound in after.Keys.Where(k => k.StartsWith("audio/"))) Assert.Equal(before[sound], after[sound]);
        Assert.NotEqual(before["logo.png"], after["logo.png"]);
        Assert.NotEqual(before["logo-small.png"], after["logo-small.png"]);
        Assert.Contains("\"x-note\"", System.Text.Encoding.UTF8.GetString(after["station.json"]));
    }

    [Fact]
    public async Task Changing_it_again_goes_on_in_the_same_copy_and_the_first_original_stays()
    {
        (MainViewModel model, string download) = await Start();
        byte[] original = File.ReadAllBytes(download);
        StationEditor station = await Rename(model, "Second name");

        model.Maker.CloseStation();
        station = await Edit(model);
        Assert.Equal((Copy, "Second name"), (station.Folder, station.Name));
        Assert.Equal([Copy], Directory.GetDirectories(Projects));
        station.Tagline = "Changed twice";
        await PutBack(model, station);
        Assert.Equal(original, File.ReadAllBytes(Kept));

        // Without the copy, the station itself is unpacked again. It is still a changed version of the first one.
        model.Maker.CloseStation();
        Directory.Delete(Copy, recursive: true);
        station = await Edit(model);
        Assert.Equal((Copy, true, "Changed twice"), (station.Folder, station.IsCopy, station.Tagline));
        station.Tagline = "Changed three times";
        await PutBack(model, station);
        Assert.Equal(original, File.ReadAllBytes(Kept));
        Assert.Equal(Hash(download), PackUnpacker.EditOf(InStations));
        Assert.Equal("Changed three times", PackLoader.Load(InStations).Pack!.Tagline);
        Assert.True(Assert.Single(model.Stations).CanRestore);
        Assert.Empty(_platform.Recycled);
    }

    [Fact]
    public async Task Putting_it_back_without_a_change_leaves_the_station_alone()
    {
        (MainViewModel model, string download) = await Start();
        DateTime written = File.GetLastWriteTimeUtc(InStations);
        StationEditor station = await Edit(model);
        await PutBack(model, station);
        Assert.Equal(written, File.GetLastWriteTimeUtc(InStations));
        Assert.Equal(File.ReadAllBytes(download), File.ReadAllBytes(InStations));
        Assert.False(Directory.Exists(Path.Combine(Stations, "originals")));
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal((false, "3 songs, 1 host clip, 1 jingle, 2 adverts"), (row.CanRestore, row.Details));

        // A change made by hand in the copy counts like one made in the app: the original is kept.
        model.Maker.CloseStation();
        string manifest = Path.Combine(Copy, "station.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"Night FM\"", "\"By hand\""));
        station = await Edit(model);
        Assert.Equal("By hand", station.Name);
        await PutBack(model, station);
        Assert.Equal(File.ReadAllBytes(download), File.ReadAllBytes(Kept));
        Assert.Equal(("By hand", true), (Assert.Single(model.Stations).Name, model.Stations[0].CanRestore));
    }

    [Fact]
    public async Task A_sound_that_was_removed_can_be_put_back()
    {
        (MainViewModel model, _) = await Start();
        StationEditor station = await Edit(model);
        SoundList songs = station.Lists[0], clips = station.Lists[1];
        SoundRow second = songs.Rows[1], clip = clips.Rows[0];
        string host = clip.HostName;
        Assert.NotEqual("", host);
        Newtonsoft.Json.Linq.JToken before = station.Project.Json.DeepClone();

        second.RemoveCommand.Execute(null);
        Assert.Equal((2, "Two removed", "Undo"), (songs.Rows.Count, model.Toasts.Current!.Text, model.Toasts.Current.ActionText));
        model.Toasts.Current.ActCommand!.Execute(null);
        Assert.Equal((second, null), (songs.Rows[1], model.Toasts.Current));       // where it was

        clip.RemoveCommand.Execute(null);
        Assert.Equal((0, null), (clips.Rows.Count, station.Project.Json["hosts"]));
        model.Toasts.Current!.ActCommand!.Execute(null);
        Assert.Equal((clip, host), (clips.Rows[0], clip.HostName));                // with its host
        Assert.True(Newtonsoft.Json.Linq.JToken.DeepEquals(before, station.Project.Json), station.Project.Json.ToString());

        // A message that was replaced by a newer one takes nothing back by itself.
        second.RemoveCommand.Execute(null);
        Toast old = model.Toasts.Current!;
        songs.Rows[0].RemoveCommand.Execute(null);
        Assert.NotSame(old, model.Toasts.Current);
        Assert.Single(songs.Rows);
    }

    [Fact]
    public async Task The_original_comes_back_when_asked_for()
    {
        (MainViewModel model, string download) = await Start();
        byte[] original = File.ReadAllBytes(download);
        await Rename(model, "My way");
        Assert.Empty(model.Drafts);         // the copy is no station of its own in the list

        StationRow row = Assert.Single(model.Stations);
        Task restore = row.RestoreCommand!.ExecuteAsync(null);
        string asked = await Answer(model, "Restore the original My way?", yes: false);
        await restore;
        Assert.Contains("Recycle Bin", asked);
        Assert.Equal("My way", Assert.Single(model.Stations).Name);
        Assert.Empty(_platform.Recycled);

        restore = row.RestoreCommand.ExecuteAsync(null);
        await Answer(model, "Restore the original My way?", yes: true);
        await restore;
        row = Assert.Single(model.Stations);
        Assert.Equal(("Night FM", false, true, "3 songs, 1 host clip, 1 jingle, 2 adverts"), (row.Name, row.CanRestore, row.CanEdit, row.Details));
        Assert.Equal(original, File.ReadAllBytes(InStations));
        Assert.False(Directory.Exists(Path.Combine(Stations, "originals")));

        // What the player made went to the Recycle Bin, not into thin air. The copy is closed and gone.
        Assert.Equal([Copy, InStations], _platform.Recycled);
        Assert.Null(model.Maker.Station);
        Assert.False(Directory.Exists(Copy));
        Assert.Empty(model.Maker.Projects);

        // Changing it again starts from the original.
        StationEditor station = await Edit(model);
        Assert.Equal(("Night FM", Copy), (station.Name, station.Folder));
    }

    [Fact]
    public async Task A_newer_version_from_its_author_replaces_the_changes_only_after_a_yes()
    {
        (MainViewModel model, string download) = await Start();
        byte[] original = File.ReadAllBytes(download);
        await Rename(model, "My way");
        byte[] mine = File.ReadAllBytes(InStations);
        string newer = await Packs.Finished(Downloads, "night-fm", "Night FM 2", version: "2.0.0", file: "night-fm-v2");

        Task add = model.Add([newer]);
        string asked = await Answer(model, "Replace your version of My way?", yes: false);
        await add;
        Assert.Contains("You changed this station yourself", asked);
        Assert.Equal(mine, File.ReadAllBytes(InStations));
        Assert.Equal(original, File.ReadAllBytes(Kept));
        Assert.True(Directory.Exists(Copy));
        Assert.Empty(_platform.Recycled);

        add = model.Add([newer]);
        await Answer(model, "Replace your version of My way?", yes: true);
        await add;
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal(("Night FM 2", false, "3 songs, 1 host clip, 1 jingle, 2 adverts"), (row.Name, row.CanRestore, row.Details));
        Assert.Equal(File.ReadAllBytes(newer), File.ReadAllBytes(InStations));
        Assert.Equal([InStations], Directory.GetFiles(Stations, "*.radiopack", SearchOption.AllDirectories));
        Assert.Equal([Copy, Kept, InStations], _platform.Recycled);
        Assert.Null(model.Maker.Station);

        // The next change is made to the new version, and that is the one that is kept.
        StationEditor station = await Rename(model, "My way 2");
        Assert.Equal((Copy, "2.0.0"), (station.Folder, station.Version));
        Assert.Equal(File.ReadAllBytes(newer), File.ReadAllBytes(Kept));

        // A version that is not changed is replaced after the usual question, as before.
        Directory.Delete(Path.Combine(_root, "stations"), recursive: true);
        await model.Refresh();
        await model.Add([download]);
        add = model.Add([newer]);
        Assert.DoesNotContain("yourself", await Answer(model, "Replace Night FM?", yes: true));
        await add;
        Assert.Equal("Night FM 2", Assert.Single(model.Stations).Name);
    }

    [Fact]
    public async Task Removing_a_changed_station_takes_the_kept_original_along()
    {
        (MainViewModel model, _) = await Start();
        await Rename(model, "My way");
        Task remove = Assert.Single(model.Stations).RemoveCommand.ExecuteAsync(null);
        Assert.Contains("the original that ACROL kept", await Answer(model, "Remove My way?", yes: true));
        await remove;
        Assert.True(model.HasNoStations);
        Assert.Equal([InStations, Kept, Copy], _platform.Recycled);
        Assert.False(Directory.Exists(Path.Combine(Stations, "originals")));

        // The copy it was changed in goes too: nothing of the station is left in the list.
        Assert.True(model.IsEmpty);
        Assert.Empty(model.Maker.Projects);
    }

    [Fact]
    public async Task What_needs_ffmpeg_says_so_and_changes_nothing()
    {
        (MainViewModel model, string download) = await Start();
        StationEditor station = await Edit(model);
        string song = Path.Combine(Music, "mine.mp3");
        Directory.CreateDirectory(Music);
        File.Copy(Samples.Tone, song);

        Task add = station.Add(station.Lists[0], [song]);
        Assert.Contains("ffmpeg is not on this computer", await Answer(model, "Adding sounds needs ffmpeg", yes: true));
        await add;
        Assert.Equal(3, station.Lists[0].Rows.Count);

        Task listen = station.Lists[0].Rows[0].PlayCommand.ExecuteAsync(null);
        await Answer(model, "Listening needs ffmpeg", yes: true);
        await listen;
        Assert.Null(_platform.Playing);

        // A sound that is no longer the one that was built cannot be passed on as it is.
        File.Copy(Samples.Tone, Path.Combine(Copy, "audio", "track-one.ogg"), overwrite: true);
        Task build = station.BuildCommand.ExecuteAsync(null);
        await Answer(model, "A station with new or changed sounds needs ffmpeg", yes: true);
        await build;
        Assert.Equal(Page.Editor, model.Page);
        Assert.Equal(File.ReadAllBytes(download), File.ReadAllBytes(InStations));
        Assert.Empty(Directory.GetFiles(Copy, "*.radiopack*"));
    }

    [FfmpegFact]
    public async Task A_song_of_the_players_own_is_added_and_only_that_one_is_encoded()
    {
        (MainViewModel model, string download) = await Start(ffmpeg: true);
        StationEditor station = await Edit(model);
        await station.Add(station.Lists[0], [Samples.Sound(Music, "mine.mp3", "My Song", "Me")]);
        Assert.Equal(["One", "Two", "Three", "My Song"], station.Lists[0].Rows.Select(r => r.Title));
        Assert.True(station.IsReady, string.Join("\n", station.Problems));
        await PutBack(model, station);

        StationRow row = Assert.Single(model.Stations);
        Assert.Equal(("4 songs, 1 host clip, 1 jingle, 2 adverts", true, true), (row.Details, row.IsEdited, row.CanRestore));
        StationPack pack = PackLoader.Load(InStations).Pack!;
        Track mine = pack.Tracks[3];
        Assert.Equal(("My Song", "Me", 2021), (mine.Title, mine.Artist, mine.Year));
        Assert.InRange(mine.LoudnessLufs!.Value, -16.5, -15.5);
        Assert.Equal(4000, mine.DurationMs!.Value, 100.0);

        Dictionary<string, byte[]> before = Packs.Entries(download), after = Packs.Entries(InStations);
        Assert.Equal(before.Count + 1, after.Count);
        foreach (string file in before.Keys.Where(k => k != "station.json")) Assert.Equal(before[file], after[file]);
        Assert.True(after["audio/track-my-song.ogg"].AsSpan().StartsWith("OggS"u8));
    }

    [FfmpegFact]
    public async Task A_station_the_player_made_is_opened_where_it_is_made()
    {
        var model = new MainViewModel([_backend], AppSettings.Load(Path.Combine(_root, "app.json")), _platform, Projects);
        await model.Refresh();
        await model.Maker.Look();
        model.Maker.NewName = "Mine FM";
        await model.Maker.CreateCommand.ExecuteAsync(null);
        StationEditor station = model.Maker.Station!;
        await station.Add(station.Lists[0], [Samples.Sound(Music, "one.mp3", "One", "Me")]);
        await station.UsePicture(Samples.Picture(Music, "cover.png", 600, 600, SKColors.Black, SKColors.White));
        Assert.False(station.IsCopy);
        await station.BuildCommand.ExecuteAsync(null);      // nothing is asked: a built station goes to the stations
        Assert.Equal((true, null), (station.IsBuilt, model.Toasts.Current));        // the page says it, and what comes next
        model.UpCommand.Execute(null);
        Assert.Null(model.Maker.Station);
        Assert.Empty(model.Drafts);         // it is in the list once, as the station it has become

        // No copy is made of it: its songs are better taken from the files they came from.
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal((true, false), (row.CanEdit, row.CanRestore));
        station = await Edit(model);
        Assert.Equal((Path.Combine(Projects, "mine-fm"), false), (station.Folder, station.IsCopy));
        Assert.Single(Directory.GetDirectories(Projects));

        // The small logo was made by the app, so the build had no picture to convert.
        Assert.Equal("logo-small.png", (string?)station.Project.Json["logoSmall"]);
        Assert.Null(PackUnpacker.EditOf(Path.Combine(Stations, "mine-fm.radiopack")));
    }
}
