using Acrol.App.Making;
using Acrol.App.ViewModels;
using Acrol.Authoring;
using Acrol.Core.Model;
using Acrol.Core.Packs;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Page = Acrol.App.ViewModels.Page;

namespace Acrol.App.Tests;

/// <summary>Runs only where ffmpeg is installed.</summary>
public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute() { if (Ffmpeg.Locate() == null) Skip = "ffmpeg is not installed."; }
}

/// <summary>Files that the tests draw and tune themselves.</summary>
internal static class Samples
{
    public static string Tone => Path.Combine(AppContext.BaseDirectory, "tone.ogg");

    public static string Picture(string folder, string name, int width, int height, SKColor back, SKColor front)
    {
        Directory.CreateDirectory(folder);
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = front };
        canvas.Clear(back);
        canvas.DrawRect(SKRect.Create(width / 2f - height / 6f, height / 3f, height / 3f, height / 3f), paint);
        string file = Path.Combine(folder, name);
        using SKData data = bitmap.Encode(name.EndsWith(".png") ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 95);
        File.WriteAllBytes(file, data.ToArray());
        return file;
    }

    /// <summary>A short tone with tags, in any format.</summary>
    public static string Sound(string folder, string name, string title, string artist, double seconds = 4)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, name);
        using var p = System.Diagnostics.Process.Start(Ffmpeg.Locate()!,
            ["-v", "error", "-y", "-f", "lavfi", "-i", $"sine=frequency=440:duration={seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}", "-metadata", "title=" + title, "-metadata", "artist=" + artist, "-metadata", "date=2021-05-04", file]);
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return file;
    }
}

public sealed class MakerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-maker-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlatform _platform = new();
    private readonly FakeBackend _backend;
    private string Stations => Path.Combine(_root, "stations");
    private string Projects => Path.Combine(_root, "projects");
    private string Music => Path.Combine(_root, "music");

    public MakerTests()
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

    private async Task<MainViewModel> Start()
    {
        var model = new MainViewModel([_backend], AppSettings.Load(Path.Combine(_root, "app.json")), _platform, Projects);
        await model.Refresh();
        await model.Maker.Look();
        return model;
    }

    private static async Task<StationEditor> Create(MainViewModel model, string name)
    {
        model.Maker.NewName = name;
        await model.Maker.CreateCommand.ExecuteAsync(null);
        return model.Maker.Station!;
    }

    private static async Task<string> Answer(MainViewModel model, string title, bool yes)
    {
        for (int i = 0; i < 3000 && !(model.Dialog.IsOpen && !model.Dialog.IsWaiting); i++) await Task.Delay(10);
        Assert.Contains(title, model.Dialog.Title);
        string text = string.Join("\n", [model.Dialog.Text, .. model.Dialog.Warnings]);
        (yes ? model.Dialog.AcceptCommand : model.Dialog.RefuseCommand).Execute(null);
        return text;
    }

    private JObject Manifest(StationEditor station) => JObject.Parse(File.ReadAllText(Path.Combine(station.Folder, "station.json")));

    [Theory]
    [InlineData("Été à Paris!", "ete-a-paris")]
    [InlineData("  K-9 / FM  ", "k-9-fm")]
    [InlineData("Радио", null)]
    [InlineData("X", null)]
    public void Names_become_ids(string name, string? id) => Assert.Equal(id, StationProject.Slug(name));

    [Theory]
    [InlineData("03 - Some Band - A Song.mp3", "A Song", "Some Band")]
    [InlineData("07. My_Song.flac", "My Song", "")]
    [InlineData("99 Balloons.mp3", "Balloons", "")]
    [InlineData("1984.mp3", "1984", "")]
    public void Labels_come_from_the_file_name_when_there_are_no_tags(string file, string title, string artist)
    {
        SongLabels labels = SongLabels.From(file, new Dictionary<string, string>());
        Assert.Equal((title, artist, null, null), (labels.Title, labels.Artist, labels.Album, labels.Year));
    }

    [Fact]
    public void Tags_win_over_the_file_name()
    {
        SongLabels labels = SongLabels.From("x - y.mp3", new Dictionary<string, string> { ["title"] = " T\n2 ", ["artist"] = "A", ["album"] = "", ["date"] = "1999-01-02" });
        Assert.Equal(new SongLabels("T 2", "A", null, 1999), labels);
    }

    [Fact]
    public void A_picture_becomes_a_logo_and_a_round_icon()
    {
        using SKBitmap wide = LogoMaker.Open(Samples.Picture(Music, "wide.jpg", 900, 600, SKColors.Navy, SKColors.Gold))!;
        using SKBitmap logo = LogoMaker.Logo(wide, 1);
        Assert.Equal((512, 512), (logo.Width, logo.Height));
        Assert.True(logo.GetPixel(256, 256).Red > 200 && logo.GetPixel(2, 2).Blue > 100);

        (double level, bool inverted) = LogoMaker.Suggest(logo);
        Assert.False(inverted);
        using SKBitmap icon = LogoMaker.Icon(logo, level, inverted);
        Assert.Equal((128, 128), (icon.Width, icon.Height));
        Assert.Equal((255, 0), (icon.GetPixel(64, 64).Alpha, icon.GetPixel(30, 64).Alpha));

        // Smaller, the picture goes on in the colour of its corners.
        using SKBitmap small = LogoMaker.Logo(wide, 0.5);
        Assert.True(small.GetPixel(256, 2) is { Blue: > 100, Red: < 20 });
    }

    [Fact]
    public void A_dark_shape_on_a_light_or_transparent_ground_becomes_white_on_black()
    {
        foreach (SKColor ground in (SKColor[])[SKColors.White, SKColors.Transparent])
        {
            using SKBitmap picture = LogoMaker.Open(Samples.Picture(Music, "dark.png", 300, 300, ground, SKColors.Black))!;
            using SKBitmap logo = LogoMaker.Logo(picture, 1);
            (double level, bool inverted) = LogoMaker.Suggest(logo);
            Assert.True(inverted);
            using SKBitmap icon = LogoMaker.Icon(logo, level, inverted);
            Assert.Equal((255, 0, 0), (icon.GetPixel(64, 64).Alpha, icon.GetPixel(20, 64).Alpha, icon.GetPixel(0, 0).Alpha));
        }
    }

    [FfmpegFact]
    public async Task A_station_goes_from_songs_to_the_stations_folder()
    {
        MainViewModel model = await Start();
        Assert.True(model.Maker.CanWork);
        Assert.False(model.Maker.CreateCommand.CanExecute(null));
        StationEditor station = await Create(model, "Été FM");
        Assert.Equal(Path.Combine(Projects, "ete-fm"), station.Folder);
        Assert.Equal(["Add a song.", "Choose a picture for the logo."], station.Problems.Order());
        Assert.False(station.IsReady);

        string text = Path.Combine(Music, "notes.txt"), broken = Path.Combine(Music, "broken.mp3");
        string[] songs = [Samples.Sound(Music, "one.mp3", "Première = 1", "Les Uns"), Samples.Sound(Music, "two.m4a", "Second", ""), text, broken];
        File.WriteAllText(text, "x");
        File.WriteAllText(broken, "x");
        Task drop = model.Drop(songs);
        string told = await Answer(model, "Some files could not be added", yes: true);
        await drop;
        Assert.Contains("notes.txt", told);
        Assert.Contains("broken.mp3", told);
        SoundList list = station.Lists[0];
        Assert.Equal(["Première = 1", "Second"], list.Rows.Select(r => r.Title));
        Assert.Equal(["audio/song-one.mp3", "audio/song-two.flac"], list.Rows.Select(r => r.File));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(station.Folder, "audio")).Length);
        Assert.Equal("0:04", list.Rows[0].LengthText);
        Assert.Equal("Songs (2)", list.Header);
        Assert.Equal("It needs an artist.", list.Rows[1].Problem);
        list.Rows[1].Artist = "Les Autres ";
        list.Rows[1].Volume = -2;

        await model.Drop([Samples.Picture(Music, "cover.jpg", 700, 500, SKColors.Navy, SKColors.Gold)]);
        station.ShowListCommand.Execute(station.Lists[1]);
        _platform.Files.Add(Samples.Sound(Music, "hello.wav", "", ""));
        await station.AddSoundsCommand.ExecuteAsync(null);
        station.Lists[1].Rows[0].HostName = "Sam";
        station.ShowListCommand.Execute(station.Lists[2]);
        _platform.Files[0] = Samples.Sound(Music, "jingle.wav", "", "", seconds: 1);
        await station.AddSoundsCommand.ExecuteAsync(null);
        Assert.NotNull(station.Lists[2].Rows[0].Hint);
        station.Tagline = "Toujours l'été";
        station.GameNews = true;
        await station.Flush();
        Assert.Empty(station.Problems);
        Assert.StartsWith("2 songs, 0:08", station.Summary);

        Task build = station.BuildCommand.ExecuteAsync(null);
        told = await Answer(model, "Été FM is built", yes: true);
        await build;
        Assert.Contains("Shorter than 3 seconds", told);
        StationRow row = Assert.Single(model.Stations);
        Assert.Equal(("Été FM", "To add", "2 songs, 1 host clip, 1 jingle"), (row.Name, row.StateText, row.Details));
        Assert.Equal((Page.Editor, true), (model.Page, station.IsBuilt));

        StationPack pack = PackLoader.Load(Path.Combine(Stations, "ete-fm.radiopack")).Pack!;
        Assert.Equal(("Les Autres", -2.0, 2021), (pack.Tracks[1].Artist, pack.Tracks[1].GainDb, pack.Tracks[1].Year));
        Assert.Equal(("Sam", SegmentKind.Chatter, IdentKind.Jingle, true), (pack.Hosts[0].Name, pack.Segments[0].Kind, pack.Idents[0].Kind, pack.GameContent.News));

        // Building again replaces both files, without asking twice.
        build = station.BuildCommand.ExecuteAsync(null);
        await Answer(model, "Été FM is built", yes: true);
        await build;
        Assert.Single(Directory.GetFiles(Stations));
    }

    [FfmpegFact]
    public async Task What_the_app_does_not_know_stays_in_the_file()
    {
        MainViewModel model = await Start();
        string folder = Path.Combine(_root, "by hand");
        Directory.CreateDirectory(folder);
        File.Copy(Samples.Tone, Path.Combine(folder, "a.ogg"));
        string logo = Samples.Picture(folder, "logo.png", 512, 512, SKColors.Black, SKColors.White);
        byte[] drawn = File.ReadAllBytes(logo);
        string manifest = Path.Combine(folder, "station.json");
        File.WriteAllText(manifest, """
            { "specVersion": "1.0", "id": "by-hand", "name": "By Hand", "x-note": { "keep": [1, 2] }, "logo": "logo.png", "rotation": { "crossfadeMs": 100 },
              "hosts": [ { "id": "sam", "name": "Sam" } ],
              "tracks": [ { "id": "aa", "file": "a.ogg", "title": "T", "artist": "A", "weight": 2.5, "introEndMs": 10 }, { "id": "bb", "file": "a.ogg", "title": "U", "artist": "A" } ],
              "segments": [ { "id": "in", "kind": "intro", "file": "a.ogg", "host": "sam", "tracks": ["bb"] }, { "id": "out", "kind": "chatter", "file": "a.ogg", "host": "sam" } ] }
            """);
        string before = File.ReadAllText(manifest);

        await model.Drop([folder]);
        StationEditor station = model.Maker.Station!;
        Assert.True(station.IsReady, string.Join("\n", station.Problems));
        Assert.Equal(Page.Editor, model.Page);
        model.Maker.CloseStation();
        Assert.Equal(before, File.ReadAllText(manifest));       // only looking changes nothing

        await model.Maker.Projects.Single(p => p.Name == "By Hand").OpenCommand.ExecuteAsync(null);
        station = model.Maker.Station!;
        station.Name = "By App";
        station.Lists[1].Rows[0].HostName = "Samuel";       // one clip of two: a new host
        station.IconLevel = 0.4;
        Assert.True(station.Save());
        JObject json = Manifest(station);
        Assert.Equal("[1,2]", json["x-note"]!["keep"]!.ToString(Newtonsoft.Json.Formatting.None));
        Assert.Equal(100, (int)json["rotation"]!["crossfadeMs"]!);
        Assert.Equal((2.5, 10), ((double)json["tracks"]![0]!["weight"]!, (int)json["tracks"]![0]!["introEndMs"]!));
        Assert.Equal(["Sam", "Samuel"], json["hosts"]!.Select(h => (string?)h["name"]));
        Assert.Equal(drawn, File.ReadAllBytes(logo));
        Assert.Equal("logo-mono.png", (string?)json["logoMono"]);

        // Letter by letter, and back to a name that exists: no hosts are left behind.
        foreach (string typed in (string[])["S", "Sa", "Sam"]) station.Lists[1].Rows[0].HostName = typed;
        Assert.Single(station.Project.Entries("hosts"));

        // A new logo never overwrites one that was drawn by hand.
        await station.UsePicture(Samples.Picture(Music, "new.png", 512, 512, SKColors.Red, SKColors.White));
        station.Lists[0].Rows[1].RemoveCommand.Execute(null);
        await station.Flush();
        Assert.Equal(drawn, File.ReadAllBytes(logo));
        Assert.Equal("logo-2.png", (string?)Manifest(station)["logo"]);
        Assert.StartsWith("It was about a song", station.Lists[1].Rows[0].Problem);
        Assert.Equal(["Host clips: 1 of 2 need a look."], station.Problems);

        // Someone edits the file by hand while it is open.
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("By App", "By Editor"));
        await model.Maker.Look();
        Assert.Equal("By Editor", model.Maker.Station!.Name);
    }

    [FfmpegFact]
    public async Task Folders_that_cannot_be_edited_are_refused()
    {
        MainViewModel model = await Start();
        Directory.CreateDirectory(Music);
        foreach ((string text, string reason) in ((string, string)[])[("{ broken", "invalid-json"), ("""{ "specVersion": "1.0", "name": 5 }""", "wrong-type"), ("""{ "specVersion": "2.0" }""", "unsupported-version")])
        {
            File.WriteAllText(Path.Combine(Music, "station.json"), text);
            Task open = model.Maker.OpenStation(Music);
            Assert.Contains(reason, await Answer(model, "cannot be opened", yes: true));
            await open;
            Assert.Null(model.Maker.Station);
            Assert.Equal(text, File.ReadAllText(Path.Combine(Music, "station.json")));
        }
    }

    [FfmpegFact]
    public async Task Files_already_there_are_not_copied_again()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Радио");
        Assert.StartsWith("station-", Path.GetFileName(station.Folder));
        string song = Samples.Sound(Music, "con.mp3", "Con", "A");
        await station.Add(station.Lists[0], [song]);
        station.Lists[0].Rows[0].RemoveCommand.Execute(null);
        await station.Add(station.Lists[0], [song, song, Path.Combine(station.Folder, "audio", "song-con.mp3")]);
        Assert.Single(Directory.GetFiles(Path.Combine(station.Folder, "audio")));
        Assert.Equal(["con", "con-2", "con-3"], station.Project.Entries("tracks").Select(t => (string?)t["id"]));
        Samples.Sound(Music, "con.mp3", "Other", "A", seconds: 5);
        await station.Add(station.Lists[0], [song]);
        Assert.Equal("audio/song-con-2.mp3", station.Lists[0].Rows[3].File);
        Assert.True(File.Exists(song));
    }

    [FfmpegFact]
    public async Task Sounds_can_be_listened_to_and_stopped()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Listen FM");
        await station.Add(station.Lists[0], [Samples.Sound(Music, "a.mp3", "A", "A"), Samples.Sound(Music, "b.mp3", "B", "B", seconds: 1)]);
        SoundRow a = station.Lists[0].Rows[0], b = station.Lists[0].Rows[1];
        Task first = a.PlayCommand.ExecuteAsync(null);
        for (int i = 0; i < 1000 && _platform.Playing == null; i++) await Task.Delay(10);
        string played = _platform.Playing!;
        Assert.True(File.Exists(played));
        Assert.Equal("Stop", a.PlayText);
        Task second = b.PlayCommand.ExecuteAsync(null);
        await first;
        Assert.False(a.IsPlaying);
        Assert.False(File.Exists(played));
        await second;       // ends by itself
        Assert.False(b.IsPlaying);
        Assert.Null(_platform.Playing);
        second = b.PlayCommand.ExecuteAsync(null);
        model.GoToCommand.Execute(Page.Stations);
        await second;
        Assert.Null(_platform.Playing);
    }

    [FfmpegFact]
    public async Task Listening_is_as_loud_as_the_station_will_be_and_follows_the_volume()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Loud FM");
        await station.Add(station.Lists[0], [Samples.Sound(Music, "a.mp3", "A", "A", seconds: 30)]);
        SoundRow song = station.Lists[0].Rows[0];
        Ffmpeg ffmpeg = await Ffmpeg.FindAsync(Ffmpeg.Locate()!, CancellationToken.None);
        double measured = (await ffmpeg.MeasureAsync(Path.Combine(station.Folder, song.File), CancellationToken.None)).Lufs;

        song.Volume = 3;
        Task listening = song.PlayCommand.ExecuteAsync(null);
        for (int i = 0; i < 1000 && _platform.Playing == null; i++) await Task.Delay(10);
        // What ffmpeg measures for the build and what the app measures for listening agree, so both bring the song to the same loudness.
        Assert.Equal(PackBuilder.TargetLufs - measured + 3, _platform.Gain, 0.5);

        double before = _platform.Gain;
        song.LouderCommand.Execute(null);
        Assert.Equal(4m, song.Volume);
        Assert.Equal(before + 1, _platform.Gain, 6);
        song.QuieterCommand.Execute(null);
        song.QuieterCommand.Execute(null);
        Assert.Equal(before - 1, _platform.Gain, 6);
        song.VolumeSteps = -10;                 // the slider
        Assert.Equal(before - 13, _platform.Gain, 6);
        song.ResetVolumeCommand.Execute(null);
        Assert.Equal(before - 3, _platform.Gain, 6);

        song.PlayCommand.Execute(null);         // stop
        await listening;
        double stopped = _platform.Gain;
        song.LouderCommand.Execute(null);       // nothing plays: nothing to follow
        Assert.Equal(stopped, _platform.Gain);
    }

    [Fact]
    public async Task The_wheel_icon_says_what_it_is_made_from()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Icon FM");
        Assert.Equal(("Choose picture", false), (station.LogoButtonText, station.HasLogo));
        _platform.Files.Add(Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold));
        await station.ChooseLogoCommand.ExecuteAsync(null);
        Assert.Equal(("Change picture", "Made from the logo.", false), (station.LogoButtonText, station.IconSourceText, station.HasOwnIcon));

        _platform.Files.Clear();
        _platform.Files.Add(Samples.Picture(Music, "mark.png", 300, 300, SKColors.White, SKColors.Black));
        await station.ChooseIconCommand.ExecuteAsync(null);
        Assert.Equal(("Made from another picture.", true), (station.IconSourceText, station.HasOwnIcon));
        byte[] Icon() { Assert.True(station.Save()); return File.ReadAllBytes(Path.Combine(station.Folder, (string)station.Project.Json["logoMono"]!)); }
        byte[] own = Icon();
        station.Zoom = 1.5;         // the logo changes; an icon with its own picture does not
        Assert.Equal(own, Icon());

        station.UseLogoForIconCommand.Execute(null);
        Assert.Equal(("Made from the logo.", false), (station.IconSourceText, station.HasOwnIcon));
        Assert.NotEqual(own, Icon());

        // Opened again: what the icon was made from is not kept, and the card does not pretend to know.
        string folder = station.Folder;
        model.Maker.CloseStation();
        await model.Maker.OpenStation(folder);
        station = model.Maker.Station!;
        Assert.Equal("Changing it here makes it again from the logo.", station.IconSourceText);
        station.IconLevel = 0.3;
        Assert.Equal("Made from the logo.", station.IconSourceText);
    }

    [Fact]
    public async Task The_volume_goes_up_and_down_by_one_and_stops_at_its_ends()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Steps FM");
        var song = new SoundRow(station, station.Lists[0], new Newtonsoft.Json.Linq.JObject { ["id"] = "a", ["file"] = "audio/a.ogg", ["title"] = "A", ["artist"] = "A" });
        Assert.Equal(("0 dB", false), (song.VolumeText, song.HasVolume));
        song.LouderCommand.Execute(null);
        Assert.Equal(("+1 dB", true, 1), (song.VolumeText, song.HasVolume, (int?)song.Json["gainDb"]));
        song.QuieterCommand.Execute(null);
        Assert.Null(song.Json["gainDb"]);       // 0 is not written
        for (int i = 0; i < 30; i++) song.QuieterCommand.Execute(null);
        Assert.Equal("-24 dB", song.VolumeText);
        for (int i = 0; i < 60; i++) song.LouderCommand.Execute(null);
        Assert.Equal("+24 dB", song.VolumeText);
    }

    [FfmpegFact]
    public async Task A_build_can_be_stopped()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Stop FM");
        await station.Add(station.Lists[0], [Samples.Sound(Music, "long.flac", "Long", "A", seconds: 600)]);
        await station.UsePicture(Samples.Picture(Music, "p.png", 100, 100, SKColors.Black, SKColors.White));
        Task build = station.BuildCommand.ExecuteAsync(null);
        for (int i = 0; i < 1000 && !model.Dialog.CanStop; i++) await Task.Delay(5);
        model.Dialog.StopWaitingCommand.Execute(null);
        await build;
        Assert.False(model.Dialog.IsOpen);
        Assert.Empty(Directory.GetFiles(station.Folder, "*.radiopack*"));
    }
}
