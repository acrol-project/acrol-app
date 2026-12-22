using Acrol.App.Design;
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

    /// <summary>Writes a WAV file of ten seconds: two of silence, six of a tone, two of silence.</summary>
    public static string Padded(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, name);
        const int rate = 48000, frames = 10 * rate;
        using var w = new BinaryWriter(File.Create(file));
        w.Write("RIFF"u8); w.Write(36 + frames * 4); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(frames * 4);
        for (int i = 0; i < frames; i++)
        {
            short level = i is >= 2 * rate and < 8 * rate ? (short)(9000 * Math.Sin(2 * Math.PI * 440 * i / rate)) : (short)0;
            w.Write(level); w.Write(level);
        }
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
        station.IconMono = true;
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
        // The first one is new to the list. The two others are that same file again: asked about, and added on a yes.
        Task adding = station.Add(station.Lists[0], [song, song, Path.Combine(station.Folder, "audio", "song-con.mp3")]);
        string asked = await Answer(model, "2 songs are already in this station", yes: true);
        await adding;
        Assert.Contains("con.mp3: the same file as \u201cCon\u201d by A", asked);
        Assert.Contains("song-con.mp3: the same file as \u201cCon\u201d by A", asked);
        Assert.Contains("The others are in the station.", asked);
        Assert.Single(Directory.GetFiles(Path.Combine(station.Folder, "audio")));
        Assert.Equal(["con", "con-2", "con-3"], station.Project.Entries("tracks").Select(t => (string?)t["id"]));
        Samples.Sound(Music, "con.mp3", "Other", "A", seconds: 5);
        await station.Add(station.Lists[0], [song]);
        Assert.Equal("audio/song-con-2.mp3", station.Lists[0].Rows[3].File);
        Assert.True(File.Exists(song));
    }

    [FfmpegFact]
    public async Task A_sound_that_is_already_there_is_asked_about()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Twice FM");
        SoundList songs = station.Lists[0], jingles = station.Lists.Single(l => l.Key == "idents");
        string one = Samples.Sound(Music, "one.mp3", "Midnight Road", "The Examples");
        await station.Add(songs, [one]);
        Assert.True(station.Save());

        async Task<string> Asked(SoundList list, string title, bool yes, params string[] files)
        {
            Task adding = station.Add(list, files);
            string text = await Answer(model, title, yes);
            await adding;
            return text;
        }

        // The very same file: asked about, and left out on Skip. Nothing changed, so nothing is to be saved.
        Assert.Contains("one.mp3: the same file as \u201cMidnight Road\u201d by The Examples", await Asked(songs, "1 song is already in this station", yes: false, one));
        Assert.Equal((1, false), (songs.Rows.Count, station.HasUnsavedChanges));
        // The same song in another format, its tags written another way: found by title, artist and length. Added on a yes.
        string flac = Samples.Sound(Music, "again.flac", "midnight  ROAD!", "the examples");
        Assert.Contains("again.flac: the same title, artist and length as \u201cMidnight Road\u201d by The Examples", await Asked(songs, "1 song is already", yes: true, flac));
        Assert.Equal((2, true), (songs.Rows.Count, station.HasUnsavedChanges));
        // Another version, clearly longer: another song.
        await station.Add(songs, [Samples.Sound(Music, "long.mp3", "Midnight Road", "The Examples", seconds: 9)]);
        Assert.Equal(3, songs.Rows.Count);
        Assert.False(model.Dialog.IsOpen);
        // Several at once: the new one goes in, and the question is one for all the others, the new one's second time included.
        string fresh = Samples.Sound(Music, "fresh.mp3", "Fresh", "B");
        string both = await Asked(songs, "2 songs are already in this station", yes: false, fresh, one, fresh);
        Assert.Contains("one.mp3: the same file", both);
        Assert.Contains("fresh.mp3: the same file as \u201cFresh\u201d by B", both);
        Assert.Contains("The others are in the station.", both);
        Assert.Equal(["Midnight Road", "midnight  ROAD!", "Midnight Road", "Fresh"], songs.Rows.Select(r => r.Title));

        // Jingles have no title: the same file, or the same name and length.
        string sting = Samples.Sound(Music, "Sting.mp3", "", "");
        await station.Add(jingles, [sting]);
        string other = Samples.Sound(Path.Combine(Music, "other"), "sting.wav", "", "");
        Assert.Contains("sting.wav: the same name and length as jingle-sting", await Asked(jingles, "1 jingle is already", yes: false, other));
        await station.Add(jingles, [Samples.Sound(Path.Combine(Music, "long"), "sting.mp3", "", "", seconds: 8)]);
        Assert.Equal(2, jingles.Rows.Count);
        // A jingle may well be a song's file: each list is looked at on its own.
        await station.Add(jingles, [one]);
        Assert.Equal(3, jingles.Rows.Count);
    }

    [FfmpegFact]
    public async Task The_table_of_songs_is_sorted_and_searched_without_changing_the_station()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Sorted FM");
        await station.UsePicture(Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold));
        SoundList songs = station.Lists[0];
        await station.Add(songs,
        [
            Samples.Sound(Music, "a.mp3", "Zebra", "alpha", seconds: 2), Samples.Sound(Music, "b.mp3", "\u00e9clair", "Charlie", seconds: 4),
            Samples.Sound(Music, "c.mp3", "apple", "Bravo", seconds: 3), Samples.Sound(Music, "d.mp3", "Mango", "", seconds: 5)
        ]);
        Assert.True(station.Save());
        string Shown() => string.Join(", ", songs.View.Select(r => r.Title));
        string added = "Zebra, \u00e9clair, apple, Mango";
        Assert.Equal((added, "4 songs", SortDirection.None), (Shown(), songs.CountText, songs.SortOne));
        Assert.Same(songs.Rows, songs.View);

        // A heading: A to Z without regard to capitals and accents, then Z to A, then as added.
        songs.SortCommand.Execute(SoundColumn.One);
        Assert.Equal(("apple, \u00e9clair, Mango, Zebra", SortDirection.Up), (Shown(), songs.SortOne));
        songs.SortCommand.Execute(SoundColumn.One);
        Assert.Equal(("Zebra, Mango, \u00e9clair, apple", SortDirection.Down), (Shown(), songs.SortOne));
        songs.SortCommand.Execute(SoundColumn.One);
        Assert.Equal((added, SortDirection.None), (Shown(), songs.SortOne));
        // By artist: a song without one comes last either way.
        songs.SortCommand.Execute(SoundColumn.Two);
        Assert.Equal(("Zebra, apple, \u00e9clair, Mango", SortDirection.Up, SortDirection.None), (Shown(), songs.SortTwo, songs.SortOne));
        songs.SortCommand.Execute(SoundColumn.Two);
        Assert.Equal("\u00e9clair, apple, Zebra, Mango", Shown());
        // By length: shortest first, then longest first. Another heading starts from rising again.
        songs.SortCommand.Execute(SoundColumn.Length);
        Assert.Equal(("Zebra, apple, \u00e9clair, Mango", SortDirection.Up, SortDirection.None), (Shown(), songs.SortLength, songs.SortTwo));
        songs.SortCommand.Execute(SoundColumn.Length);
        Assert.Equal(("Mango, \u00e9clair, apple, Zebra", SortDirection.Down), (Shown(), songs.SortLength));

        // Searching: titles and artists alike, every word, capitals and accents aside. The order asked for stays.
        songs.Search = "ECLAIR";
        Assert.Equal(("\u00e9clair", "1 of 4", true, false), (Shown(), songs.CountText, songs.IsSearching, songs.NothingFound));
        songs.Search = " bra ";
        Assert.Equal(("apple, Zebra", "2 of 4"), (Shown(), songs.CountText));
        songs.Search = "bra app";
        Assert.Equal("apple", Shown());
        songs.Search = "polka";
        Assert.Equal((0, "0 of 4", true, "No songs match \u201cpolka\u201d."), (songs.View.Count(), songs.CountText, songs.NothingFound, songs.NothingFoundText));
        songs.ClearSearchCommand.Execute(null);
        Assert.Equal(("", 4, false), (songs.Search, songs.View.Count(), songs.NothingFound));

        // None of this is a change to the station: its file keeps the order the songs were added in.
        Assert.False(station.HasUnsavedChanges);
        Assert.Equal(added, string.Join(", ", station.Project.Entries("tracks").Select(t => (string?)t["title"])));

        // A title that is typed does not make its row jump; the next sort puts it in its place.
        songs.SortCommand.Execute(SoundColumn.One);
        songs.SortCommand.Execute(SoundColumn.One);
        songs.SortCommand.Execute(SoundColumn.One);
        songs.SortCommand.Execute(SoundColumn.One);
        Assert.Equal("apple, \u00e9clair, Mango, Zebra", Shown());
        songs.Rows[0].Title = "Banjo";
        Assert.Equal("apple, \u00e9clair, Mango, Banjo", Shown());
        // A song that is added or removed takes or leaves its place in the order, and in the search.
        await station.Add(songs, [Samples.Sound(Music, "e.mp3", "Cello", "Delta", seconds: 6)]);
        Assert.Equal(("apple, Banjo, Cello, \u00e9clair, Mango", "5 songs"), (Shown(), songs.CountText));
        songs.Search = "an";
        Assert.Equal("Banjo, Mango", Shown());
        songs.Rows[0].RemoveCommand.Execute(null);
        Assert.Equal(("Mango", "1 of 4"), (Shown(), songs.CountText));
        // What needs a look is not left hidden behind a search: Mango has no artist.
        songs.Search = "cello";
        Assert.Equal(station.Songs, station.Next!.Section);
        station.GoToNextCommand.Execute(null);
        Assert.Equal(("", station.Songs), (songs.Search, station.Current));
        Assert.Contains("Mango", Shown());

        // Other lists sort by their file and their host.
        SoundList clips = station.Lists.Single(l => l.Key == "segments");
        Assert.Equal(("File", "Host", true, "Search files and hosts", "0 host clips"), (clips.ColumnOne, clips.ColumnTwo, clips.HasColumnTwo, clips.SearchHint, clips.CountText));
        await station.Add(clips, [Samples.Sound(Music, "morning.mp3", "", ""), Samples.Sound(Music, "evening.mp3", "", "", seconds: 3)]);
        clips.Rows[0].HostName = "Rita";
        clips.SortCommand.Execute(SoundColumn.One);
        Assert.Equal(["clip-evening", "clip-morning"], clips.View.Select(r => r.Name));
        clips.Search = "rita";
        Assert.Equal(("clip-morning", "1 of 2"), (clips.View.Single().Name, clips.CountText));
        clips.Search = "";
        clips.Rows[1].RemoveCommand.Execute(null);
        Assert.Equal("1 host clip", clips.CountText);
        Assert.False(station.Lists.Single(l => l.Key == "idents").HasColumnTwo);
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
        await second;       // ends by itself
        Assert.False(b.IsPlaying);
        Assert.Null(_platform.Playing);
        // The last sound that was heard is kept, so that hearing it again starts at once. The one before is gone.
        Assert.False(File.Exists(played));
        Assert.True(double.IsNaN(b.Position));
        second = b.PlayCommand.ExecuteAsync(null);
        for (int i = 0; i < 1000 && _platform.Playing == null; i++) await Task.Delay(10);
        played = _platform.Playing!;
        Assert.True(File.Exists(played));
        Assert.True(station.Save());
        model.GoToCommand.Execute(Page.Stations);
        await second;
        Assert.Null(_platform.Playing);
        Assert.False(File.Exists(played));      // nothing is left behind when the station is closed
    }

    [FfmpegFact]
    public async Task Changes_wait_for_Save_unless_the_app_is_set_to_save_them()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Save FM");
        string file = Path.Combine(station.Folder, "station.json"), folder = station.Folder;
        Assert.Equal((false, true, false), (model.AutoSave, station.ShowsSave, station.HasUnsavedChanges));
        Assert.False(station.SaveChangesCommand.CanExecute(null));

        // A change shows at once in what is left to do, and is in the file only after Save.
        station.Genre = "Pop";
        await model.Drop([Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold)]);
        await station.Add(station.Lists[0], [Samples.Sound(Music, "a.mp3", "A", "A")]);
        for (int i = 0; i < 300 && station.Problems.Count > 0; i++) await Task.Delay(10);
        Assert.Empty(station.Problems);
        Assert.True(station.IsReady && station.HasUnsavedChanges);
        Assert.Equal((SaveState.Unsaved, "Not saved", (string?)null), (station.SaveState, station.SaveText, station.SaveProblem));
        Assert.DoesNotContain("Pop", File.ReadAllText(file));
        Assert.False(File.Exists(Path.Combine(folder, "logo.png")));
        string song = station.Project.FullPath(station.Lists[0].Rows[0].File);
        Assert.True(File.Exists(song));

        // Leaving asks. Cancel stays.
        Task leaving = model.GoToCommand.ExecuteAsync(Page.Stations);
        Assert.True(model.Dialog.IsOpen);
        Assert.Equal(("Save the changes to Save FM?", "Save", "Don't save", "Cancel"), (model.Dialog.Title, model.Dialog.Yes, model.Dialog.Other, model.Dialog.No));
        model.Dialog.RefuseCommand.Execute(null);
        await leaving;
        Assert.Equal((Page.Editor, station, true), (model.Page, model.Maker.Station, station.HasUnsavedChanges));
        // Don't save goes, and leaves the folder as it was saved last: the song that came with the changes is taken out again.
        leaving = model.BackCommand.ExecuteAsync(null);
        if (!model.Dialog.IsOpen) leaving = model.UpCommand.ExecuteAsync(null);
        Assert.True(model.Dialog.IsOpen);
        model.Dialog.TakeOtherCommand.Execute(null);
        await leaving;
        Assert.Equal((Page.Stations, null), (model.Page, model.Maker.Station));
        Assert.DoesNotContain("Pop", File.ReadAllText(file));
        Assert.False(File.Exists(song) || File.Exists(Path.Combine(folder, "logo.png")));
        Assert.Null(model.Toasts.Current);

        // Save keeps it, and then nothing is asked. Opening another station asks too.
        await model.Maker.OpenStation(folder);
        station = model.Maker.Station!;
        station.Genre = "Rock";
        await model.Drop([Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold)]);
        await station.Add(station.Lists[0], [Samples.Sound(Music, "a.mp3", "A", "A")]);
        Assert.True(station.SaveChangesCommand.CanExecute(null));
        await station.SaveChangesCommand.ExecuteAsync(null);
        Assert.Equal((false, "Saved", SaveState.Saved), (station.HasUnsavedChanges, station.SaveText, station.SaveState));
        Assert.Contains("Rock", File.ReadAllText(file));
        Assert.True(File.Exists(song) && File.Exists(Path.Combine(folder, "logo.png")));
        station.Genre = "Jazz";
        Task other = Create(model, "Other FM");
        Assert.True(model.Dialog.IsOpen);
        model.Dialog.AcceptCommand.Execute(null);       // Save
        await other;
        Assert.Contains("Jazz", File.ReadAllText(file));
        Assert.Equal("Other FM", model.Maker.Station!.Name);
        Assert.True(File.Exists(song));
        await model.GoToCommand.ExecuteAsync(Page.Stations);
        Assert.Equal((Page.Stations, false), (model.Page, model.Dialog.IsOpen));

        // Set to save by itself: no button, no question. What waited is saved when the setting is turned on.
        await model.Maker.OpenStation(folder);
        station = model.Maker.Station!;
        station.Genre = "Soul";
        model.AutoSave = true;
        Assert.Equal((true, false, false), (AppSettings.Load(Path.Combine(_root, "app.json")).AutoSave, station.ShowsSave, station.HasUnsavedChanges));
        Assert.Contains("Soul", File.ReadAllText(file));
        station.Genre = "Funk";
        Assert.Equal((SaveState.Saving, "Saving"), (station.SaveState, station.SaveText));
        for (int i = 0; i < 300 && station.HasUnsavedChanges; i++) await Task.Delay(10);
        Assert.Contains("Funk", File.ReadAllText(file));
        station.Genre = "Disco";
        await model.GoToCommand.ExecuteAsync(Page.Stations);
        Assert.Equal((Page.Stations, false), (model.Page, model.Dialog.IsOpen));
        Assert.Contains("Disco", File.ReadAllText(file));
        model.AutoSave = false;
        await model.Maker.OpenStation(folder);
        Assert.True(model.Maker.Station!.ShowsSave);
    }

    [FfmpegFact]
    public async Task A_sound_starts_ends_and_fades_where_it_is_put()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Trim FM");
        await model.Drop([Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold)]);
        await station.Add(station.Lists[0], [Samples.Padded(Music, "padded.wav"), Samples.Sound(Music, "b.mp3", "B", "B")]);
        SoundRow row = station.Lists[0].Rows[0], other = station.Lists[0].Rows[1];
        (row.Title, row.Artist) = ("Padded", "A");
        JObject Json() => (JObject)Manifest(station)["tracks"]![0]!;
        Assert.Equal((false, false, "0:10"), (row.CanTrim, row.HasTrim, row.LengthText));
        row.Start = 3;                  // nothing to hold on to before the sound was read
        Assert.False(row.HasTrim);

        // Opening the part reads the sound: it can be drawn, and where its silence ends is known.
        other.IsTrimming = true;
        row.IsTrimming = true;
        for (int i = 0; i < 1500 && !row.CanTrim; i++) await Task.Delay(10);
        Assert.Equal((true, false, true), (row.IsTrimming, other.IsTrimming, row.CanTrim));
        Assert.Equal(1000, row.Peaks!.Count);
        Assert.Equal((10, 1.95, 8.25), (Math.Round(row.FileSeconds, 2), Math.Round(row.Start, 2), Math.Round(row.End, 2)));
        Assert.Equal(("Automatic", "Automatic", "0:01.95", "0:08.25", "0:06", "Plays 0:06.30 of 0:10.00"), (row.StartHint, row.EndHint, row.StartText, row.EndText, row.LengthText, row.PlaysText));
        Assert.False(row.HasTrim);

        // Dragged, typed or nudged.
        row.Start = 3.004;
        Assert.Equal(("Set by you", "Automatic", "0:03.00", true), (row.StartHint, row.EndHint, row.StartText, row.HasTrim));
        row.SetStartCommand.Execute("0:02,5");
        row.SetEndCommand.Execute("7.25");
        Assert.Equal((2.5, 7.25, "Set by you"), (row.Start, row.End, row.EndHint));
        foreach (string nonsense in (string[])["", "soon", "1:75", "-3", "1:2:3"]) row.SetEndCommand.Execute(nonsense);
        Assert.Equal(7.25, row.End);
        row.EndLaterCommand.Execute(null);
        row.StartEarlierCommand.Execute(null);
        Assert.Equal((2.4, 7.35), (row.Start, row.End));
        // The two never cross, and neither leaves the sound.
        row.End = 1;
        Assert.Equal(2.9, row.End);
        row.End = 99;
        Assert.Equal(10, row.End);
        row.Start = -5;
        Assert.Equal(0, row.Start);
        (row.Start, row.End) = (2.5, 7.25);
        Assert.True(station.Save());
        Assert.Equal((2500, 7250), ((int)Json()["trimStartMs"]!, (int)Json()["trimEndMs"]!));

        // Fades: hundredths of a second, and never more than the sound is long.
        for (int i = 0; i < 3; i++) row.FadeOutLongerCommand.Execute(null);
        row.SetFadeInCommand.Execute("1,2");
        Assert.Equal((1.2, 1.5, "1.2", "1.5"), (row.FadeIn, row.FadeOut, row.FadeInText, row.FadeOutText));
        row.SetFadeInCommand.Execute("30");
        Assert.Equal(3.25, row.FadeIn);
        row.FadeInShorterCommand.Execute(null);
        row.SetFadeOutCommand.Execute("0.444");
        Assert.Equal((2.75, 0.44, "0.44", "2.75"), (row.FadeIn, row.FadeOut, row.FadeOutText, row.FadeInText));
        row.FadeIn = 2.7;
        Assert.Equal("2.7", row.FadeInText);
        row.SetFadeOutCommand.Execute("0,4");
        row.End = 4;                    // what is left is shorter than the fades were
        Assert.Equal((1.5, 0.0), (row.FadeIn, row.FadeOut));
        Assert.True(station.Save());
        Assert.Equal((1500, null), ((int)Json()["fadeInMs"]!, Json()["fadeOutMs"]));
        row.FadeInShorterCommand.Execute(null);
        row.FadeInShorterCommand.Execute(null);
        row.FadeInShorterCommand.Execute(null);
        row.FadeInShorterCommand.Execute(null);
        Assert.Equal(0, row.FadeIn);
        row.ResetTrimCommand.Execute(null);
        Assert.True(station.Save());
        Assert.Equal((false, 1.95, 8.25), (row.HasTrim, Math.Round(row.Start, 2), Math.Round(row.End, 2)));
        Assert.DoesNotContain(Json().Properties(), p => p.Name.StartsWith("trim") || p.Name.StartsWith("fade"));

        // The view: all of it, or twelve seconds around an end. This sound is shorter than that.
        row.ViewAtEnd = true;
        Assert.Equal((false, true, 0, 10), (row.ViewWhole, row.ViewAtEnd, row.ViewStart, Math.Round(row.ViewEnd, 2)));
        row.ViewWhole = true;

        // Listening plays what the game will: the part between the two, with its fades.
        (row.Start, row.End, row.FadeOut) = (2.5, 7, 1);
        StationEditor.ReplayDelay = TimeSpan.FromMilliseconds(20);
        Task listening = row.PlayCommand.ExecuteAsync(null);
        for (int i = 0; i < 1000 && _platform.Playing == null; i++) await Task.Delay(10);
        Assert.Equal((new Listening.Cut(2.5, 7, 0, 1), 2.5, 1), (_platform.Cut, _platform.From, _platform.Plays));
        for (int i = 0; i < 300 && double.IsNaN(row.Position); i++) await Task.Delay(10);
        Assert.InRange(row.Position, 2.5, 7);
        // A click in the sound plays from there, and the button plays its last seconds.
        row.SeekCommand.Execute(5.5);
        for (int i = 0; i < 300 && _platform.Plays < 2; i++) await Task.Delay(10);
        Assert.Equal((5.5, true), (_platform.From, row.IsPlaying));
        // And again, as often as wanted, while it plays: each click is taken.
        foreach (double place in (double[])[4.25, 6, 3])
        {
            int before = _platform.Plays;
            Assert.True(row.SeekCommand.CanExecute(place));
            row.SeekCommand.Execute(place);
            for (int i = 0; i < 300 && (_platform.Plays == before || !row.IsPlaying); i++) await Task.Delay(10);
            Assert.Equal((before + 1, place, true), (_platform.Plays, _platform.From, row.IsPlaying));
        }
        int played = _platform.Plays;
        Assert.True(row.PlayEndCommand.CanExecute(null));
        row.PlayEndCommand.Execute(null);
        row.PlayEndCommand.Execute(null);
        for (int i = 0; i < 300 && _platform.Plays < played + 2; i++) await Task.Delay(10);
        Assert.Equal((played + 2, 3), (_platform.Plays, _platform.From));
        // A change while it plays is heard a moment later: the end from its last seconds, the start from the start.
        row.End = 6.5;
        for (int i = 0; i < 300 && _platform.Plays < played + 3; i++) await Task.Delay(10);
        Assert.Equal((new Listening.Cut(2.5, 6.5, 0, 1), 2.5), (_platform.Cut, _platform.From));
        row.FadeIn = 0.5;
        for (int i = 0; i < 300 && _platform.Plays < played + 4; i++) await Task.Delay(10);
        Assert.Equal((new Listening.Cut(2.5, 6.5, 0.5, 1), 2.5), (_platform.Cut, _platform.From));
        row.PlayCommand.Execute(null);      // stop
        await listening;
        for (int i = 0; i < 300 && row.IsPlaying; i++) await Task.Delay(10);
        Assert.Equal((false, null, true), (row.IsPlaying, _platform.Playing, double.IsNaN(row.Position)));
        row.End = 6;
        await Task.Delay(100);
        Assert.Equal(played + 4, _platform.Plays);   // nothing plays: nothing starts

        // The built station has exactly that part.
        await station.Flush();
        Assert.Empty(station.Problems);
        Assert.StartsWith("2 songs, 0:08", station.Summary);
        await station.BuildCommand.ExecuteAsync(null);     // nothing to tell: no question
        Assert.True(station.IsBuilt);
        Track built = PackLoader.Load(Path.Combine(Stations, "trim-fm.radiopack")).Pack!.Tracks[0];
        Assert.Equal(3500, built.DurationMs!.Value, 20.0);
        Assert.False(built.IsShaped);
        Assert.InRange(built.LoudnessLufs!.Value, -16.4, -15.6);
        Assert.True(row.HasTrim);           // and the station keeps what was chosen, to change it again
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

    /// <summary>A square picture with a quarter of each colour: red and green above, blue and white below.</summary>
    private static SKBitmap Quarters(int width = 200, int height = 200)
    {
        var picture = new SKBitmap(width, height);
        using var canvas = new SKCanvas(picture);
        foreach ((int x, int y, SKColor colour) in ((int, int, SKColor)[])[(0, 0, SKColors.Red), (1, 0, SKColors.Lime), (0, 1, SKColors.Blue), (1, 1, SKColors.White)])
        {
            using var paint = new SKPaint { Color = colour };
            canvas.DrawRect(SKRect.Create(x * width / 2f, y * height / 2f, width / 2f, height / 2f), paint);
        }
        return picture;
    }

    [Fact]
    public void A_picture_can_be_moved_scaled_flipped_and_turned_in_its_square()
    {
        using SKBitmap picture = Quarters();
        (SKColor, SKColor, SKColor, SKColor) Corners(Placement place)
        {
            using SKBitmap logo = LogoMaker.Logo(picture, place);
            return (logo.GetPixel(128, 128), logo.GetPixel(384, 128), logo.GetPixel(128, 384), logo.GetPixel(384, 384));
        }
        Placement centred = Placement.Centred;
        Assert.Equal((SKColors.Red, SKColors.Lime, SKColors.Blue, SKColors.White), Corners(centred));
        Assert.Equal((SKColors.Lime, SKColors.Red, SKColors.White, SKColors.Blue), Corners(centred with { FlipX = true }));
        Assert.Equal((SKColors.Blue, SKColors.White, SKColors.Red, SKColors.Lime), Corners(centred with { FlipY = true }));
        // A quarter turn to the right: what was at the left is at the top.
        Assert.Equal((SKColors.Blue, SKColors.Red, SKColors.White, SKColors.Lime), Corners(centred with { Angle = 90 }));
        Assert.Equal(Corners(centred with { Angle = 270 }), Corners(centred with { Angle = -90 }));
        Assert.Equal(Corners(centred with { FlipX = true, FlipY = true }), Corners(centred with { Angle = 180 }));
        // Turned by any angle, the picture keeps its size and its middle: its corners leave the square, and what is behind it shows there.
        using (SKBitmap tilted = LogoMaker.Logo(picture, centred with { Angle = 45, Backdrop = Backdrop.Black }))
            Assert.Equal((SKColors.Black, SKColors.Red, SKColors.Lime, SKColors.White, SKColors.Blue),
                (tilted.GetPixel(20, 20), tilted.GetPixel(256, 100), tilted.GetPixel(412, 256), tilted.GetPixel(256, 412), tilted.GetPixel(100, 256)));

        // Half the size: the picture is in the middle, and what is behind it shows around it.
        using (SKBitmap small = LogoMaker.Logo(picture, centred with { ScaleX = 0.5, ScaleY = 0.5, Backdrop = Backdrop.White }))
            Assert.Equal((SKColors.White, SKColors.Red, SKColors.White), (small.GetPixel(10, 10), small.GetPixel(200, 200), small.GetPixel(500, 256)));
        // Half as wide only: it still reaches the top and the bottom.
        using (SKBitmap narrow = LogoMaker.Logo(picture, centred with { ScaleX = 0.5, Backdrop = Backdrop.Black }))
            Assert.Equal((SKColors.Black, SKColors.Red, SKColors.Blue), (narrow.GetPixel(10, 256), narrow.GetPixel(200, 10), narrow.GetPixel(200, 500)));

        // All the way to the right: half of a picture that just fills the square is still in it.
        Assert.Equal((SKColors.Black, SKColors.Red), (Corners(centred with { OffsetX = 1, Backdrop = Backdrop.Black }).Item1, Corners(centred with { OffsetX = 1 }).Item2));
        Assert.Equal(SKColors.Red, Corners(centred with { OffsetY = 1 }).Item3);
        // A wide picture: all the way to a side shows its far end, and nothing behind it.
        using SKBitmap wide = Quarters(400, 200);
        using (SKBitmap left = LogoMaker.Logo(wide, centred with { OffsetX = 1 }))
            Assert.Equal((SKColors.Red, SKColors.Red, SKColors.Blue), (left.GetPixel(2, 128), left.GetPixel(509, 128), left.GetPixel(509, 384)));
        using (SKBitmap right = LogoMaker.Logo(wide, centred with { OffsetX = -1 }))
            Assert.Equal((SKColors.Lime, SKColors.Lime), (right.GetPixel(2, 128), right.GetPixel(509, 128)));
    }

    [Fact]
    public async Task The_logo_is_placed_with_sliders_and_buttons()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Place FM");
        station.LogoPlace.ScaleX = 2;         // nothing to place yet
        Assert.Equal((1, false), (station.LogoPlace.ScaleX, station.LogoPlace.IsPlaced));
        Directory.CreateDirectory(Music);
        string file = Path.Combine(Music, "quarters.png");
        using (SKBitmap picture = Quarters()) File.WriteAllBytes(file, LogoMaker.Png(picture));
        await station.UsePicture(file);
        byte[] Logo() { Assert.True(station.Save()); return File.ReadAllBytes(Path.Combine(station.Folder, (string)station.Project.Json["logo"]!)); }
        SKColor At(int x, int y) { using SKBitmap logo = SKBitmap.Decode(Logo()); return logo.GetPixel(x, y); }
        byte[] centred = Logo();
        Assert.Equal(("Size", true, false), (station.LogoPlace.ScaleText, station.LogoPlace.SameScale, station.LogoPlace.IsPlaced));

        // Width and height go together until they are let go of each other.
        station.LogoPlace.ScaleX = 0.5;
        Assert.Equal((0.5, 0.5, true), (station.LogoPlace.ScaleX, station.LogoPlace.ScaleY, station.LogoPlace.IsPlaced));
        station.LogoPlace.SameScale = false;
        station.LogoPlace.ScaleY = 1;
        Assert.Equal((0.5, 1, "Width"), (station.LogoPlace.ScaleX, station.LogoPlace.ScaleY, station.LogoPlace.ScaleText));
        Assert.Equal((SKColors.Red, SKColors.Blue), (At(200, 10), At(200, 500)));
        station.LogoPlace.SameScale = true;
        Assert.Equal((0.5, 0.5), (station.LogoPlace.ScaleX, station.LogoPlace.ScaleY));

        station.LogoPlace.ResetCommand.Execute(null);
        Assert.Equal((1, 1, false), (station.LogoPlace.ScaleX, station.LogoPlace.ScaleY, station.LogoPlace.IsPlaced));
        Assert.Equal(centred, Logo());
        station.LogoPlace.FlipX = true;
        Assert.Equal(SKColors.Lime, At(128, 128));
        station.LogoPlace.FlipX = false;
        station.LogoPlace.TurnRightCommand.Execute(null);
        Assert.Equal((90, SKColors.Blue), (station.LogoPlace.Angle, At(128, 128)));
        station.LogoPlace.TurnLeftCommand.Execute(null);
        station.LogoPlace.TurnLeftCommand.Execute(null);
        Assert.Equal((-90, SKColors.Lime), (station.LogoPlace.Angle, At(128, 128)));
        // The slider turns by single degrees, and the buttons go on from wherever it is, round and round.
        station.LogoPlace.Angle = 100.4;
        Assert.Equal(100, station.LogoPlace.Angle);
        station.LogoPlace.TurnRightCommand.Execute(null);
        Assert.Equal(-170, station.LogoPlace.Angle);
        station.LogoPlace.TurnLeftCommand.Execute(null);
        station.LogoPlace.TurnLeftCommand.Execute(null);
        Assert.Equal(10, station.LogoPlace.Angle);
        station.LogoPlace.Angle = 500;
        Assert.Equal(180, station.LogoPlace.Angle);
        station.LogoPlace.ResetCommand.Execute(null);
        station.LogoPlace.OffsetX = 1;
        station.LogoPlace.Backdrop = 2;
        Assert.Equal((SKColors.White, SKColors.Red), (At(128, 128), At(384, 128)));
        station.LogoPlace.ResetCommand.Execute(null);
        Assert.Equal((0, 0), (station.LogoPlace.OffsetX, station.LogoPlace.Backdrop));

        // A station that is opened again starts from its logo as it is, and the picture it came with is not written over.
        string folder = station.Folder, first = (string)station.Project.Json["logo"]!;
        Assert.Equal(centred, Logo());
        model.Maker.CloseStation();
        await model.Maker.OpenStation(folder);
        station = model.Maker.Station!;
        Assert.False(station.LogoPlace.IsPlaced);
        station.LogoPlace.FlipY = true;
        Assert.Equal(SKColors.Blue, At(128, 128));
        Assert.NotEqual(first, (string)station.Project.Json["logo"]!);
        Assert.Equal(centred, File.ReadAllBytes(Path.Combine(folder, first)));
    }

    [Fact]
    public async Task The_wheel_shows_the_logo_or_another_picture_as_it_is_or_white_on_black()
    {
        MainViewModel model = await Start();
        StationEditor station = await Create(model, "Icon FM");
        Assert.Equal(("Choose picture", false, false), (station.LogoButtonText, station.HasLogo, station.IconMono));
        _platform.Files.Add(Samples.Picture(Music, "cover.png", 600, 600, SKColors.Navy, SKColors.Gold));
        await station.ChooseLogoCommand.ExecuteAsync(null);
        JObject json = station.Project.Json;
        byte[] File_(string field) { Assert.True(station.Save()); return File.ReadAllBytes(Path.Combine(station.Folder, (string)json[field]!)); }

        // As it is: the wheel shows the logo, and nothing is made white on black unless that is asked for.
        Assert.Equal(("Change picture", "Made from the logo.", false, false), (station.LogoButtonText, station.IconSourceText, station.HasOwnIcon, station.IconMono));
        Assert.NotNull(json["logoSmall"]);      // that it shows is seen in the tests of the window: a picture is only drawn while the app runs
        Assert.Null(json["logoMono"]);
        byte[] small = File_("logoSmall");
        using (SKBitmap decoded = SKBitmap.Decode(small)) Assert.Equal((128, true, true), (decoded.Width, decoded.GetPixel(64, 64).Red > 200, decoded.GetPixel(5, 64).Blue > 100));
        Assert.True(station.IsReady || station.Problems.All(p => !p.Contains("icon")), string.Join("\n", station.Problems));

        // The wheel's picture is placed on its own, on top of the logo, which stays where it is.
        byte[] logo = File_("logo");
        station.IconPlace.ScaleX = 0.5;
        Assert.Equal((true, false, 0.5), (station.IconPlace.IsPlaced, station.LogoPlace.IsPlaced, station.IconPlace.ScaleY));
        using (SKBitmap decoded = SKBitmap.Decode(File_("logoSmall"))) Assert.Equal((128, true), (decoded.Width, decoded.GetPixel(64, 64).Red > 200));
        Assert.NotEqual(small, File_("logoSmall"));
        Assert.Equal(logo, File_("logo"));
        // The logo moves, and the wheel follows with its own placement kept.
        station.LogoPlace.FlipX = true;
        Assert.True(station.IconPlace.IsPlaced);
        station.LogoPlace.ResetCommand.Execute(null);
        station.IconPlace.ResetCommand.Execute(null);
        Assert.Equal(small, File_("logoSmall"));
        Assert.Equal(logo, File_("logo"));

        // White on black, like the game's own.
        station.IconMono = true;
        byte[] mono = File_("logoMono");
        using (SKBitmap decoded = SKBitmap.Decode(mono)) Assert.Equal((255, 0), (decoded.GetPixel(64, 64).Alpha, decoded.GetPixel(20, 64).Alpha));
        station.IconInverted = !station.IconInverted;
        Assert.NotEqual(mono, File_("logoMono"));
        station.IconMono = false;
        Assert.Null(json["logoMono"]);
        Assert.True(station.Save());
        Assert.Null(Manifest(station)["logoMono"]);

        // Another picture for the wheel: the logo can change without it.
        _platform.Files.Clear();
        _platform.Files.Add(Samples.Picture(Music, "mark.png", 300, 300, SKColors.White, SKColors.Black));
        await station.ChooseIconCommand.ExecuteAsync(null);
        Assert.Equal(("Made from another picture.", true), (station.IconSourceText, station.HasOwnIcon));
        byte[] own = File_("logoSmall");
        Assert.NotEqual(small, own);
        station.LogoPlace.ScaleX = 1.5;
        Assert.Equal(own, File_("logoSmall"));
        station.IconPlace.OffsetX = 0.5;
        Assert.NotEqual(own, File_("logoSmall"));
        station.IconPlace.ResetCommand.Execute(null);
        Assert.Equal(own, File_("logoSmall"));
        _platform.Files.Clear();
        _platform.Files.Add(Samples.Picture(Music, "other.png", 600, 600, SKColors.DarkGreen, SKColors.Gold));
        await station.ChooseLogoCommand.ExecuteAsync(null);
        Assert.Equal(own, File_("logoSmall"));
        Assert.True(station.HasOwnIcon);

        // Opened again, the station still knows that the wheel has a picture of its own, and whether it is white on black.
        station.IconMono = true;
        Assert.True(station.Save());
        string folder = station.Folder;
        model.Maker.CloseStation();
        await model.Maker.OpenStation(folder);
        station = model.Maker.Station!;
        json = station.Project.Json;
        Assert.Equal((true, true, "Made from another picture."), (station.IconMono, station.HasOwnIcon, station.IconSourceText));
        station.IconLevel = 0.3;        // made again from the wheel's own picture, not from the logo
        using (SKBitmap decoded = SKBitmap.Decode(File_("logoMono"))) Assert.Equal((0, 255), (decoded.GetPixel(64, 64).Alpha, decoded.GetPixel(20, 64).Alpha));

        station.UseLogoForIconCommand.Execute(null);
        Assert.Equal(("Made from the logo.", false), (station.IconSourceText, station.HasOwnIcon));
        using (SKBitmap decoded = SKBitmap.Decode(File_("logoSmall"))) Assert.True(decoded.GetPixel(5, 64).Green > 60 && decoded.GetPixel(5, 64).Red < 40);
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
