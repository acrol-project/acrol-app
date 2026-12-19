using Acrol.App.Backends;
using Acrol.App.ViewModels;
using Acrol.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Page = Acrol.App.ViewModels.Page;

namespace Acrol.App.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Uses the real window, with the mouse, without a screen. Set ACROL_SCREENSHOTS to a folder to see it.</summary>
[Collection("Window")]     // one at a time: there is only one application
public sealed class WindowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-app-window-" + Guid.NewGuid().ToString("N"));
    private string Stations => Path.Combine(_root, "stations");
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static void Picture(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("ACROL_SCREENSHOTS") is { Length: > 0 } folder) frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    private static void Click(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Button button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        Assert.True(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{name} cannot be clicked");
        Point middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task Until(Func<bool> condition, int seconds = 15)
    {
        for (int i = 0; i < seconds * 100 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Every_screen_works_with_the_mouse()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            Packs.Write(Stations, "one", "Night Drive FM");
            Packs.Write(Stations, "two", "The longest station name that is allowed");
            var backend = new FakeBackend(Stations)
            {
                LoaderFound = false,
                GameList = [new("enhanced", "GTA V Enhanced", @"C:\E"), new("legacy", "GTA V Legacy", @"C:\L"), new("other", "Another Game", null)]
            };
            backend.InGame["one"] = "Night Drive FM";
            backend.InGame["three"] = "Desert Talk";
            var window = new MainWindow();
            var model = new MainViewModel([backend], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform(), Path.Combine(_root, "projects"));
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading);
            Assert.Equal(Page.Setup, model.Page);
            Picture(window, "setup");
            Click(window, "SettingsTab");
            Assert.True(model.OnSettings);
            Picture(window, "settings");
            Click(window, "StationsTab");
            Picture(window, "stations");

            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            Picture(window, "stations-dark");
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;

            Click(window, "UpdateButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Picture(window, "question");
            Click(window, "NoButton");
            await Until(() => model.IsIdle && !model.IsReading && !model.Dialog.IsOpen);
            Assert.Equal(2, backend.InGame.Count);

            var copied = new TaskCompletionSource();
            backend.WhileChanging = () => copied.Task;
            backend.WindowsAllows = true;
            Click(window, "UpdateButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Picture(window, "permission");
            Click(window, "YesButton");
            await Until(() => model.IsChangingGame && model.Dialog.IsWaiting);
            Picture(window, "progress");
            window.Close();
            Assert.True(window.IsVisible);      // not while the game is being changed
            copied.SetResult();
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Picture(window, "done");
            Click(window, "YesButton");
            await Until(() => !model.Dialog.IsOpen);
            Assert.Equal(["one", "two"], backend.InGame.Keys.Order());

            backend.Error = "The state file is damaged.";
            await model.Refresh();
            Picture(window, "failure");
            window.Close();
            Assert.False(window.IsVisible);
            return true;
        }, CancellationToken.None);
    }

    /// <summary>Coming back from Explorer or the file panel also makes the window look at the game, at the same moment.</summary>
    [Fact]
    public async Task Stations_can_be_dropped_and_picked_while_the_game_is_looked_at()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            string downloads = Path.Combine(_root, "downloads");
            var backend = new FakeBackend(Stations) { Delay = TimeSpan.FromMilliseconds(300) };
            var platform = new FakePlatform();
            var window = new MainWindow();
            var model = new MainViewModel([backend], AppSettings.Load(Path.Combine(_root, "app.json")), platform, Path.Combine(_root, "projects"));
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading);
            model.Page = Page.Stations;

            using var files = new DataTransfer();
            files.Add(DataTransferItem.CreateFile(await window.StorageProvider.TryGetFileFromPathAsync(new Uri(Packs.Write(downloads, "one", "One FM")))));
            Task look = model.Refresh();
            var middle = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);
            window.DragDrop(middle, RawDragEventType.DragEnter, files, DragDropEffects.Copy);
            window.DragDrop(middle, RawDragEventType.DragOver, files, DragDropEffects.Copy);
            Assert.True(model.IsReading);
            window.DragDrop(middle, RawDragEventType.Drop, files, DragDropEffects.Copy);
            await Until(() => model.Stations.Count == 1);
            await look;

            platform.Packs.Add(Packs.Write(downloads, "two", "Two FM"));
            await Until(() => !model.IsReading);
            look = model.Refresh();
            Click(window, "AddButton");
            await Until(() => model.Stations.Count == 2);
            await look;
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    [FfmpegFact]
    public async Task A_station_is_made_with_the_mouse()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            string music = Path.Combine(_root, "music");
            var platform = new FakePlatform();
            var backend = new FakeBackend(Stations);
            var window = new MainWindow();
            var model = new MainViewModel([backend], AppSettings.Load(Path.Combine(_root, "app.json")), platform, Path.Combine(_root, "projects"));
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading && model.Maker.CanWork);
            Click(window, "MakerTab");
            Picture(window, "maker-list");

            window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "NewNameBox").Focus();
            window.KeyTextInput("Night Drive FM");
            Click(window, "CreateButton");
            await Until(() => model.Maker.Station?.Problems.Count == 2);
            StationEditor station = model.Maker.Station!;
            Picture(window, "maker-new");

            platform.Files.AddRange([Samples.Sound(music, "one.mp3", "Midnight Road", "The Examples"), Samples.Sound(music, "two.flac", "No Artist Yet", "")]);
            Click(window, "AddSoundsButton");
            await Until(() => station.Lists[0].Rows.Count == 2 && !model.Dialog.IsOpen && station.Problems.Count == 2);
            platform.Files.Clear();
            platform.Files.Add(Samples.Picture(music, "cover.png", 800, 600, SkiaSharp.SKColors.MidnightBlue, SkiaSharp.SKColors.Gold));
            Click(window, "LogoButton");
            await Until(() => station.Icon != null && station.Problems.Count == 1);
            Picture(window, "maker-station");
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            Picture(window, "maker-station-dark");
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;

            Click(window, "AdjustButton");
            Picture(window, "maker-adjust");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

            // Typing goes through the box, spaces included.
            TextBox artist = window.GetVisualDescendants().OfType<TextBox>().Last(b => b.PlaceholderText == "Artist");
            artist.Focus();
            window.KeyTextInput("Some ");
            window.KeyTextInput("Band");
            await Until(() => station.IsReady);
            Assert.Equal(("Some Band", "Some Band"), (artist.Text, station.Lists[0].Rows[1].Artist));

            Click(window, "BuildButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Picture(window, "maker-done");
            Click(window, "YesButton");
            await Until(() => model.OnStations && model.Stations.Count == 1);
            Picture(window, "maker-added");

            // Closing the window saves what was typed a moment ago.
            station.Genre = "Synth";
            window.Close();
            Assert.Contains("Synth", File.ReadAllText(Path.Combine(station.Folder, "station.json")));
            return true;
        }, CancellationToken.None);
    }

    /// <summary>The buttons of a station's row, and the station maker on a computer without ffmpeg.</summary>
    [Fact]
    public async Task A_station_is_changed_and_restored_with_the_mouse()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            await Packs.Finished(Stations, "night-fm", "Night Drive FM");
            Packs.Write(Stations, "two", "Another station");
            var backend = new FakeBackend(Stations);
            backend.InGame["night-fm"] = "Night Drive FM";
            var window = new MainWindow();
            var model = new MainViewModel([backend], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform(), Path.Combine(_root, "projects"));
            model.Maker.LocateFfmpeg = () => null;
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading && model.Stations.Count == 2);
            model.Page = Page.Stations;

            void ClickRow(string text)
            {
                Dispatcher.UIThread.RunJobs();
                Button button = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text && b.IsEffectivelyVisible);
                Point middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseMove(middle);
                window.MouseDown(middle, MouseButton.Left);
                window.MouseUp(middle, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }

            ClickRow("Edit");
            await Until(() => model.OnMaker && model.Maker.Station is { IsReady: true } && !model.Dialog.IsOpen);
            StationEditor station = model.Maker.Station!;
            Assert.True(station.IsCopy);
            Picture(window, "edit-copy");

            station.ShowListCommand.Execute(station.Lists[3]);
            Click(window, "RemoveAllButton");
            await Until(() => model.Dialog.IsOpen);
            Picture(window, "edit-remove-all");
            Click(window, "YesButton");
            await Until(() => station.Lists[3].Rows.Count == 0 && !model.Dialog.IsOpen);
            Click(window, "AddSoundsButton");       // nothing to pick, so nothing to say
            Picture(window, "edit-no-adverts");
            await station.Flush();

            Click(window, "BuildButton");
            await Until(() => model.OnStations && model.Stations.Any(s => s.CanRestore) && !model.IsReading);
            Picture(window, "edit-put-back");

            ClickRow("Restore original");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Picture(window, "edit-restore");
            Click(window, "YesButton");
            await Until(() => !model.Dialog.IsOpen && !model.IsReading && model.Stations.Count == 2 && !model.Stations.Any(s => s.CanRestore));
            Assert.Null(model.Maker.Station);
            Picture(window, "edit-restored");
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    /// <summary>Opens a copy of a real station, when ACROL_STATION names its folder.</summary>
    [FfmpegFact]
    public async Task A_real_station_can_be_looked_at()
    {
        if (Environment.GetEnvironmentVariable("ACROL_STATION") is not { Length: > 0 } real) return;
        string folder = Path.Combine(_root, Path.GetFileName(real));
        foreach (string file in Directory.GetFiles(real, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(folder, Path.GetRelativePath(real, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            var window = new MainWindow();
            var model = new MainViewModel([new FakeBackend(Stations)], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform(), Path.Combine(_root, "projects"));
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading && model.Maker.CanWork);
            await model.Drop([folder]);
            StationEditor station = model.Maker.Station!;
            await Until(() => station.Lists.SelectMany(l => l.Rows).All(r => r.LengthText != ""));
            Assert.True(station.IsReady, string.Join("\n", station.Problems));
            Picture(window, "real-songs");
            station.ShowListCommand.Execute(station.Lists[1]);
            Picture(window, "real-clips");
            station.IconLevel = 0.55;
            Click(window, "BuildButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting, seconds: 120);
            Picture(window, "real-done");
            Click(window, "YesButton");
            await Until(() => model.Stations.Count == 1);
            Picture(window, "real-added");
            window.Close();
            return true;
        }, CancellationToken.None);
    }
}
