using Acrol.App.Backends;
using Acrol.App.ViewModels;
using Acrol.App.Views;
using Acrol.App.Design;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

    /// <summary>Checks what every screen must hold to, and saves a picture of it: light and dark, and at the smallest size the window can have.</summary>
    private static void Picture(Window window, string name, bool all = false)
    {
        Dispatcher.UIThread.RunJobs();
        DesignTests.EveryIconButtonHasAName(window);
        string? folder = Environment.GetEnvironmentVariable("ACROL_SCREENSHOTS") is { Length: > 0 } f ? f : null;
        void Save(string suffix)
        {
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (folder != null) frame.Save(Path.Combine(folder, name + suffix + ".png"), new PngBitmapEncoderOptions());
        }
        Save("");
        if (!all) return;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Save("-dark");
        Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        (double width, double height) = (window.Width, window.Height);
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        Save("-small");
        (window.Width, window.Height) = (width, height);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, Button button, string name)
    {
        Assert.True(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{name} cannot be clicked");
        Point middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name), name);
    }

    /// <summary>Clicks a button inside the card of this name: the two pictures have the same controls.</summary>
    private static void Click(Window window, string card, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Button button = In(window, card).OfType<Button>().Single(b => b.Name == name);
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Click(window, button, card + " " + name);
    }

    private static IEnumerable<Visual> In(Window window, string card) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == card).GetVisualDescendants();

    /// <summary>Clicks the button that a screen reader would call by this name: an icon button, or the row of a station.</summary>
    private static void ClickCalled(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Click(window, window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == name && b.IsEffectivelyVisible), name);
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
            File.WriteAllText(Path.Combine(Stations, "broken.radiopack"), "not a station");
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
            Assert.Equal((Page.Setup, "2 of 4 ready"), (model.Page, model.SetupProgress));
            Picture(window, "setup", all: true);
            Click(window, "SettingsTab");
            Assert.True(model.OnSettings);
            Picture(window, "settings", all: true);
            Assert.Contains(window.GetVisualDescendants().OfType<ComboBox>(), b => b.Name == "AccentBox" && b.SelectedIndex == 0 && b.ItemCount == 6);
            // Saving is by hand unless this is ticked.
            CheckBox autoSave = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "AutoSaveBox");
            Assert.False(autoSave.IsChecked == true || model.AutoSave);
            autoSave.IsChecked = true;
            Assert.True(model.AutoSave);
            autoSave.IsChecked = false;
            Assert.False(model.AutoSave);
            Click(window, "StationsTab");
            Picture(window, "stations-unusable");
            File.Delete(Path.Combine(Stations, "broken.radiopack"));
            await model.Refresh();
            Picture(window, "stations", all: true);

            // Back goes to where you were, with the keyboard as with the mouse.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            Assert.True(model.OnSettings);
            model.BackCommand.Execute(null);
            Assert.True(model.OnSetup);
            Click(window, "StationsTab");

            Click(window, "UpdateButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Assert.Equal(["Story Mode only.", "Something to know."], model.Dialog.Warnings);       // the rule of the game, every time it is changed
            Picture(window, "question", all: true);
            Click(window, "ChangesButton");
            Assert.True(model.Dialog.ShowsChanges);
            Picture(window, "question-files");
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
            Picture(window, "stations-current");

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
            Picture(window, "stations-empty", all: true);

            using var files = new DataTransfer();
            files.Add(DataTransferItem.CreateFile(await window.StorageProvider.TryGetFileFromPathAsync(new Uri(Packs.Write(downloads, "one", "One FM")))));
            Task look = model.Refresh();
            var middle = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);
            window.DragDrop(middle, RawDragEventType.DragEnter, files, DragDropEffects.Copy);
            window.DragDrop(middle, RawDragEventType.DragOver, files, DragDropEffects.Copy);
            Assert.True(model.IsReading && model.IsDragging);
            Picture(window, "stations-dragging");
            window.DragDrop(middle, RawDragEventType.Drop, files, DragDropEffects.Copy);
            Assert.False(model.IsDragging);
            await Until(() => model.Stations.Count == 1);
            await look;
            Assert.Equal("One FM added", model.Toasts.Current?.Text);
            Picture(window, "stations-added");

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

    /// <summary>From nothing to a station that waits for the game, following what the bar at the bottom says comes next.</summary>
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
            model.Page = Page.Stations;
            Click(window, "NewStationButton");
            Assert.True(model.Maker.IsNaming);
            TextBox name = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "NewNameBox");
            Assert.True(name.IsFocused);        // it can be typed at once
            window.KeyTextInput("Night Drive FM");
            Picture(window, "stations-naming");
            Click(window, "CreateButton");
            await Until(() => model.OnEditor && model.Maker.Station?.Problems.Count == 2);
            StationEditor station = model.Maker.Station!;
            Assert.Equal((station.Identity, "Choose a picture for the logo.", "and 1 more"), (station.Current, station.Next!.Text, station.MoreSteps));
            Picture(window, "editor-new", all: true);

            platform.Files.Add(Samples.Picture(music, "cover.png", 800, 600, SkiaSharp.SKColors.MidnightBlue, SkiaSharp.SKColors.Gold));
            Click(window, "LogoButton");
            await Until(() => station.Icon != null && station.Problems.Count == 1);
            Picture(window, "editor-identity", all: true);
            // What must be filled in says so, to the eye and to a screen reader, and every field explains itself.
            TextBox nameBox = window.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == "Name, required");
            Assert.StartsWith("What the station is called", AutomationProperties.GetHelpText(nameBox));
            Assert.Contains(window.GetVisualDescendants().OfType<Acrol.App.Design.HelpTip>(), h => AutomationProperties.GetName(h) == "About Frequency" && h.Text!.StartsWith("Optional."));
            // The logo and the icon of the radio wheel are two things, each with its own picture and its own controls.
            Assert.Equal(("Change picture", "Made from the logo.", false), (station.LogoButtonText, station.IconSourceText, station.HasOwnIcon));
            platform.Files.Clear();
            platform.Files.Add(Samples.Picture(music, "mark.png", 300, 300, SkiaSharp.SKColors.White, SkiaSharp.SKColors.Black));
            window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "IconCard").BringIntoView();
            Dispatcher.UIThread.RunJobs();
            Click(window, "IconButton");
            await Until(() => station.HasOwnIcon);
            Assert.Equal("Made from another picture.", station.IconSourceText);
            Picture(window, "editor-icon", all: true);
            // White on black is a choice, and what belongs to it shows only then.
            CheckBox mono = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "MonoBox");
            bool WhiteShows() => window.GetVisualDescendants().OfType<Slider>().Any(s => s.Name == "IconSlider" && s.IsEffectivelyVisible);
            Assert.Equal((false, false), (mono.IsChecked, WhiteShows()));
            mono.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(station.IconMono && WhiteShows() && station.Project.Json["logoMono"] != null);
            window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "IconCard").BringIntoView();
            Dispatcher.UIThread.RunJobs();
            Picture(window, "editor-icon-mono", all: true);
            mono.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Null(station.Project.Json["logoMono"]);
            Assert.False(WhiteShows());
            // The logo is placed with what is in its card.
            window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LogoCard").BringIntoView();
            Dispatcher.UIThread.RunJobs();
            // Behind the pen, so that the card stays short.
            Slider Slide(string card, string name) => In(window, card).OfType<Slider>().Single(s => s.Name == name);
            ToggleButton pen = window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "LogoEditButton");
            bool Open(string card) => In(window, card).OfType<Slider>().Any(s => s.Name == "ScaleSlider" && s.IsEffectivelyVisible);
            Assert.False(Open("LogoCard"));
            Picture(window, "editor-pictures-closed", all: true);
            Click(window, "LogoEditButton");
            Assert.True(station.LogoPlace.IsEditing && Slide("LogoCard", "ScaleSlider").IsEffectivelyVisible);
            Slider height = Slide("LogoCard", "ScaleYSlider");
            Assert.False(height.IsEffectivelyVisible);
            Click(window, "LogoCard", "SameScaleButton");
            Assert.True(!station.LogoPlace.SameScale && height.IsEffectivelyVisible);
            Click(window, "LogoCard", "FlipXButton");
            Click(window, "LogoCard", "TurnRightButton");
            Assert.Equal((true, 90, true), (station.LogoPlace.FlipX, station.LogoPlace.Angle, station.LogoPlace.IsPlaced));
            Assert.Contains("changed", pen.Classes);
            Slide("LogoCard", "AngleSlider").Value = 20;
            Assert.Equal(20, station.LogoPlace.Angle);
            station.LogoPlace.ScaleX = 0.6;
            station.LogoPlace.OffsetY = -0.4;
            Assert.False(station.IconPlace.IsPlaced);       // the wheel's own placement is another matter
            Picture(window, "editor-logo-placed", all: true);
            Click(window, "LogoCard", "ResetPlaceButton");
            Assert.Equal((false, 0, false, true, 1.0), (station.LogoPlace.FlipX, station.LogoPlace.Angle, station.LogoPlace.IsPlaced, station.LogoPlace.SameScale, station.LogoPlace.ScaleX));
            Assert.DoesNotContain("changed", pen.Classes);
            Click(window, "LogoEditButton");
            Assert.False(Open("LogoCard"));
            // The wheel's picture has the same, on its own.
            window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "IconCard").BringIntoView();
            Assert.False(Open("IconCard"));
            Click(window, "IconEditButton");
            Slide("IconCard", "ScaleSlider").Value = 0.5;
            Click(window, "IconCard", "TurnLeftButton");
            Assert.Equal((0.5, 0.5, -90, true, false), (station.IconPlace.ScaleX, station.IconPlace.ScaleY, station.IconPlace.Angle, station.IconPlace.IsPlaced, station.LogoPlace.IsPlaced));
            window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "IconCard").BringIntoView();
            Picture(window, "editor-icon-placed", all: true);
            Click(window, "IconCard", "ResetPlaceButton");
            Assert.False(station.IconPlace.IsPlaced);
            Click(window, "IconEditButton");
            Click(window, "IconFromLogoButton");
            await Until(() => !station.HasOwnIcon);
            platform.Files.Clear();

            // The bar leads to what is left.
            Click(window, "NextButton");
            Assert.Equal(station.Songs, station.Current);
            Picture(window, "editor-songs-empty");
            platform.Files.Clear();
            platform.Files.AddRange([Samples.Sound(music, "one.mp3", "Midnight Road", "The Examples"), Samples.Sound(music, "two.flac", "No Artist Yet", "")]);
            Click(window, "AddFirstButton");
            await Until(() => station.Lists[0].Rows.Count == 2 && !model.Dialog.IsOpen && station.Problems.Count == 1);
            Assert.Equal((SectionMark.Done, SectionMark.Problem, SectionMark.None), (station.Identity.Mark, station.Songs.Mark, station.Clips.Mark));
            Picture(window, "editor-songs", all: true);
            // A table: every heading stands above its column, whatever the rows hold.
            SoundList songs = station.Lists[0];
            T Named<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);
            double Left(Visual v) => v.TranslatePoint(default, window)!.Value.X;
            double Right(Visual v) => v.TranslatePoint(new Point(v.Bounds.Width, 0), window)!.Value.X;
            void Aligned()
            {
                Dispatcher.UIThread.RunJobs();
                Control rows = Named<ItemsControl>("SoundRows");
                TextBox title = rows.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == "Title");
                TextBox artist = rows.GetVisualDescendants().OfType<TextBox>().First(b => AutomationProperties.GetName(b) == "Artist");
                Button level = rows.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Volume");
                TextBlock length = rows.GetVisualDescendants().OfType<TextBlock>().First(b => b.Text == songs.View.First().LengthText && b.Classes.Contains("num"));
                Assert.Equal(Left(title), Left(Named<SortHeader>("SortOneHeader")), 0.5);
                Assert.Equal(Left(artist), Left(Named<SortHeader>("SortTwoHeader")), 0.5);
                Assert.Equal(Right(length), Right(Named<SortHeader>("SortLengthHeader")) - 8, 0.5);
                Control stepper = level.FindAncestorOfType<Border>()!;
                TextBlock heading = Named<Grid>("SoundHeadings").GetVisualDescendants().OfType<TextBlock>().Single(b => b.Text == "Volume");
                Assert.InRange(Left(heading), Left(stepper), Right(stepper));
                Grid row = title.FindAncestorOfType<Grid>()!;
                Assert.Equal((Left(row), row.Bounds.Width, row.ColumnDefinitions.Count), (Left(Named<Grid>("SoundHeadings")), Named<Grid>("SoundHeadings").Bounds.Width, 7));
            }
            Aligned();
            // A click on a heading sorts by it and shows which way; a third click gives the order back.
            SortHeader byTitle = Named<SortHeader>("SortOneHeader");
            Assert.Equal("Title, not sorted", AutomationProperties.GetName(byTitle));
            Click(window, "SortOneHeader");
            Click(window, "SortOneHeader");
            Assert.Equal((SortDirection.Down, "Title, sorted Z to A"), (byTitle.Direction, AutomationProperties.GetName(byTitle)));
            Assert.Equal(["No Artist Yet", "Midnight Road"], songs.View.Select(r => r.Title));
            Assert.Contains(":down", byTitle.Classes);
            Aligned();
            Picture(window, "editor-songs-sorted", all: true);
            Click(window, "SortLengthHeader");
            Assert.Equal((SortDirection.Up, SortDirection.None, "Length, sorted shortest first"), (songs.SortLength, byTitle.Direction, AutomationProperties.GetName(Named<SortHeader>("SortLengthHeader"))));
            Click(window, "SortLengthHeader");
            Click(window, "SortLengthHeader");
            Assert.Equal(SoundColumn.None, songs.SortBy);
            // Ctrl+F goes to the search box. What is typed there narrows the list, and Esc empties it.
            window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Control);
            TextBox search = Named<TextBox>("SearchBox");
            Assert.True(search.IsFocused);
            window.KeyTextInput("midnight exam");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(("Midnight Road", "1 of 2"), (songs.View.Single().Title, Named<TextBlock>("CountText").Text));
            Aligned();
            Picture(window, "editor-songs-searched", all: true);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal(("", 2), (songs.Search, songs.View.Count()));
            window.KeyTextInput("polka");
            Dispatcher.UIThread.RunJobs();
            Assert.True(Named<EmptyState>("NothingFound").IsEffectivelyVisible);
            Picture(window, "editor-songs-nothing-found", all: true);
            Click(window, "ClearSearchLink");
            Assert.Equal(("", "2 songs"), (songs.Search, Named<TextBlock>("CountText").Text));
            // The same file once more: asked about before it is added.
            platform.Files.Clear();
            platform.Files.Add(Path.Combine(music, "one.mp3"));
            Click(window, "AddSoundsButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Assert.Equal(("1 song is already in this station", "Add anyway", "Skip"), (model.Dialog.Title, model.Dialog.Yes, model.Dialog.No));
            Picture(window, "editor-songs-twice", all: true);
            Click(window, "NoButton");
            await Until(() => !model.Dialog.IsOpen);
            Assert.Equal(2, songs.Rows.Count);
            // Minus at the left, plus at the right, and the number between them opens the slider.
            SoundRow first = station.Lists[0].Rows[0];
            Button louder = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Louder");
            Button quieter = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Quieter");
            Button volume = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Volume");
            Assert.True(quieter.Bounds.X < volume.Bounds.X && volume.Bounds.X < louder.Bounds.X);
            Click(window, louder, "Louder");
            Click(window, louder, "Louder");
            Click(window, quieter, "Quieter");
            Assert.Equal((1m, "+1 dB"), (first.Volume, (string?)volume.Content));
            Click(window, volume, "Volume");
            Assert.True(volume.Flyout!.IsOpen);
            Picture(window, "editor-volume", all: true);
            volume.Flyout.Hide();
            first.Volume = 0;

            // The scissors open the part where a sound starts, ends and fades: the sound drawn along its length, with two handles.
            ToggleButton trim = window.GetVisualDescendants().OfType<ToggleButton>().First(b => AutomationProperties.GetName(b) == "Start, end and fades");
            Click(window, trim, "Start, end and fades");
            await Until(() => first.CanTrim && !first.IsReading);
            Dispatcher.UIThread.RunJobs();
            Assert.True(first.IsTrimming && trim.IsChecked == true);
            Timeline timeline = window.GetVisualDescendants().OfType<Timeline>().Single(t => t.IsEffectivelyVisible);
            Assert.Equal((first.FileSeconds, first.Start, first.End), (timeline.Length, timeline.Start, timeline.End));
            Assert.True(timeline.Bounds.Width > 300 && timeline.Bounds.Height >= 72);
            // Dragging the handle at the left to the middle of the sound.
            Point Place(double time) => timeline.TranslatePoint(new Point(time / timeline.Length * timeline.Bounds.Width, timeline.Bounds.Height / 2), window)!.Value;
            window.MouseMove(Place(first.Start));
            window.MouseDown(Place(first.Start), MouseButton.Left);
            window.MouseMove(Place(1));
            window.MouseMove(Place(2));
            window.MouseUp(Place(2), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, first.Start, 0.05);
            Assert.Equal("Set by you", first.StartHint);
            // A click between the handles asks to listen from there; outside them it does nothing.
            int plays = platform.Plays;
            window.MouseDown(Place(1), MouseButton.Left);
            window.MouseUp(Place(1), MouseButton.Left);
            await Task.Delay(50);
            Assert.Equal(plays, platform.Plays);
            window.MouseDown(Place(3), MouseButton.Left);
            window.MouseUp(Place(3), MouseButton.Left);
            await Until(() => platform.Plays == plays + 1);
            Assert.Equal(3, platform.From, 0.05);
            station.StopPlaying();
            // Typing a time counts on Enter, and what cannot be a time is put back.
            StepBox end = window.GetVisualDescendants().OfType<StepBox>().Single(b => b.Label == "End" && b.IsEffectivelyVisible);
            TextBox typed = end.GetVisualDescendants().OfType<TextBox>().Single();
            typed.Focus();
            typed.SelectAll();
            window.KeyTextInput("0:03,5");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal((3.5, "0:03.50"), (first.End, typed.Text));
            typed.SelectAll();
            window.KeyTextInput("later");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal((3.5, "0:03.50"), (first.End, typed.Text));
            // The step buttons at its sides, and the fades.
            Button later = end.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "0.1 s later");
            Click(window, later, "0.1 s later");
            Assert.Equal(3.6, first.End);
            StepBox fadeOut = window.GetVisualDescendants().OfType<StepBox>().Single(b => b.Label == "Fade out, in seconds" && b.IsEffectivelyVisible);
            Click(window, fadeOut.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "0.5 s longer"), "0.5 s longer");
            first.FadeIn = 0.3;
            Assert.Equal((0.3, 0.5, 0.5), (timeline.FadeIn, timeline.FadeOut, first.FadeOut));
            first.Position = 2.6;
            Picture(window, "editor-trim", all: true);
            first.Position = double.NaN;
            // Each fade has a corner at the top to pull: from where the sound starts, into it.
            (first.FadeIn, first.FadeOut) = (0, 0);
            Point Top(double time, double aside) => timeline.TranslatePoint(new Point(time / timeline.Length * timeline.Bounds.Width + aside, 5), window)!.Value;
            window.MouseMove(Top(first.Start, 6));
            Assert.Equal("Fade in", ToolTip.GetTip(timeline));
            window.MouseDown(Top(first.Start, 6), MouseButton.Left);
            window.MouseMove(Top(first.Start + 0.4, 6));
            window.MouseMove(Top(first.Start + 0.75, 6));
            window.MouseUp(Top(first.Start + 0.75, 6), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0.75, first.FadeIn, 0.03);
            Assert.Equal((2.0, 0.0), (Math.Round(first.Start, 1), first.FadeOut));
            window.MouseMove(Top(first.End, -6));
            Assert.Equal("Fade out", ToolTip.GetTip(timeline));
            window.MouseDown(Top(first.End, -6), MouseButton.Left);
            window.MouseMove(Top(first.End - 0.5, -6));
            window.MouseMove(Top(0, 0));                    // too far: a fade ends where the other begins
            window.MouseUp(Top(0, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(first.End - first.Start, first.FadeIn + first.FadeOut, 0.011);
            Assert.Equal(0.75, first.FadeIn, 0.03);
            // Lower down the same line is the start itself.
            window.MouseMove(Place(first.Start));
            Assert.Equal("Start", ToolTip.GetTip(timeline));
            Picture(window, "editor-trim-fades", all: true);
            // A closer look at an end. This sound is short, so all of it stays in view.
            RadioButton atEnd = window.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Content as string == "End" && b.IsEffectivelyVisible);
            atEnd.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(first.ViewAtEnd && !first.ViewWhole);
            // Reset gives the sound back to the automatic cut, and the scissors close the part.
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Reset" && b.IsEffectivelyVisible && b.Command == first.ResetTrimCommand), "Reset");
            Assert.False(first.HasTrim);
            Click(window, trim, "Start, end and fades");
            Assert.False(first.IsTrimming);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Timeline>(), t => t.IsEffectivelyVisible);

            // Typing goes through the box, spaces included.
            TextBox artist = window.GetVisualDescendants().OfType<TextBox>().Last(b => b.PlaceholderText == "Artist");
            artist.Focus();
            window.KeyTextInput("Some ");
            window.KeyTextInput("Band");
            await Until(() => station.IsReady);
            Assert.Equal(("Some Band", "Some Band"), (artist.Text, station.Lists[0].Rows[1].Artist));
            station.Lists[0].Rows[0].Volume = -3;
            Picture(window, "editor-ready");
            Click(window, "OptionsSection");
            Assert.True(station.OnOptions);
            Picture(window, "editor-options");

            // Built, it is in the stations, and the same place offers the game.
            Click(window, "BuildButton");
            await Until(() => station.IsBuilt && model.Stations.Count == 1 && !model.Dialog.IsOpen && !model.IsReading, seconds: 60);
            Assert.True(model.OnEditor);
            Picture(window, "editor-built");
            Click(window, "EditorUpdateButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
            Click(window, "NoButton");
            await Until(() => model.IsIdle && !model.Dialog.IsOpen);

            // A change waits for Save: the button, or Ctrl+S.
            string file = Path.Combine(station.Folder, "station.json");
            Button save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SaveButton");
            Assert.True(save.IsEffectivelyVisible && !save.IsEffectivelyEnabled);
            station.Genre = "Synth";
            Dispatcher.UIThread.RunJobs();
            Assert.True(save.IsEffectivelyEnabled && station.HasUnsavedChanges);
            Assert.Equal("Not saved", station.SaveText);
            SaveMark mark = window.GetVisualDescendants().OfType<SaveMark>().Single();
            Assert.Equal((SaveState.Unsaved, "Not saved", true), (mark.State, AutomationProperties.GetName(mark), mark.IsEffectivelyVisible));
            Assert.Contains(":unsaved", mark.Classes);
            await Task.Delay(600);
            Assert.DoesNotContain("Synth", File.ReadAllText(file));
            Picture(window, "editor-unsaved");
            Click(window, "SaveButton");
            Assert.Contains("Synth", File.ReadAllText(file));
            Assert.Equal((false, "Saved", false), (station.HasUnsavedChanges, station.SaveText, save.IsEffectivelyEnabled));
            Assert.Equal((SaveState.Saved, "Saved"), (mark.State, (string?)ToolTip.GetTip(mark)));
            Assert.Contains(":saved", mark.Classes);
            station.Genre = "Synthwave";
            window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
            Assert.Contains("Synthwave", File.ReadAllText(file));

            // Leaving with a change that is not saved asks first. Cancel stays, Save saves and goes, and then the app says that the
            // station in the list is not that new yet.
            station.Genre = "Synth";
            // The way back lights up whole when the mouse is on it.
            Button back = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Back" && b.IsEffectivelyVisible);
            Point onBack = back.TranslatePoint(new Point(back.Bounds.Width / 2, back.Bounds.Height / 2), window)!.Value;
            window.MouseMove(onBack);
            Assert.True(back.TranslatePoint(default, window)!.Value.X >= back.FindAncestorOfType<PageHeader>()!.TranslatePoint(default, window)!.Value.X);
            Picture(window, "editor-back-hover");
            ClickCalled(window, "Back");
            Assert.True(model.OnEditor && model.Dialog.IsOpen);
            Assert.Equal(("Save the changes to Night Drive FM?", "Save", "Don't save", "Cancel"), (model.Dialog.Title, model.Dialog.Yes, model.Dialog.Other, model.Dialog.No));
            Picture(window, "leave-unsaved", all: true);
            Click(window, "NoButton");
            Assert.True(model.OnEditor && !model.Dialog.IsOpen && station.HasUnsavedChanges && model.Maker.Station == station);
            ClickCalled(window, "Back");
            Click(window, "YesButton");
            Assert.True(model.OnStations && model.Maker.Station == null);
            Assert.Contains("\"Synth\"", File.ReadAllText(file));
            Assert.Equal(("Night Drive FM: saved, not built yet", "Open"), (model.Toasts.Current!.Text, model.Toasts.Current.ActionText));
            Assert.Equal((1, 0), (model.Rows.Count, model.Drafts.Count));
            Picture(window, "stations-built");
            Click(window, "ToastButton");
            await Until(() => model.OnEditor && model.Maker.Station != null);
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    /// <summary>A long list of songs is no heavier than a short one: for the eye, and for the app.</summary>
    [Fact]
    public async Task A_thousand_songs_open_scroll_sort_and_search_at_once()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            // A station as its maker left it: a thousand songs, each with a file of its own.
            const int count = 1000;
            string folder = Path.Combine(_root, "long"), audio = Path.Combine(folder, "audio");
            Directory.CreateDirectory(audio);
            byte[] tone = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "tone.ogg"));
            var tracks = new Newtonsoft.Json.Linq.JArray();
            for (int i = 0; i < count; i++)
            {
                File.WriteAllBytes(Path.Combine(audio, $"song-{i}.ogg"), [.. tone, (byte)i, (byte)(i >> 8)]);
                tracks.Add(new Newtonsoft.Json.Linq.JObject
                {
                    ["id"] = $"song-{i}", ["file"] = $"audio/song-{i}.ogg", ["title"] = $"Song {(i * 7919) % count:000}", ["artist"] = $"Group{i % 40:00}", ["durationMs"] = 60000 + i * 100
                });
            }
            File.WriteAllText(Path.Combine(folder, "station.json"),
                new Newtonsoft.Json.Linq.JObject { ["specVersion"] = "1.0", ["id"] = "long-fm", ["name"] = "Long FM", ["tracks"] = tracks }.ToString());

            var window = new MainWindow();
            var model = new MainViewModel([new FakeBackend(Stations)], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform(), Path.Combine(_root, "projects"));
            model.Maker.LocateFfmpeg = () => null;
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var times = new List<string>();
            void Timed(string what, double atMost)
            {
                Dispatcher.UIThread.RunJobs();
                times.Add($"{what}: {clock.ElapsedMilliseconds} ms");
                Assert.True(clock.Elapsed.TotalSeconds < atMost, $"{what} took {clock.ElapsedMilliseconds} ms");
                clock.Restart();
            }

            await model.Maker.OpenStation(folder);
            await Until(() => model.OnEditor && model.Maker.Station != null && !model.Dialog.IsOpen);
            StationEditor station = model.Maker.Station!;
            SoundList songs = station.Lists[0];
            Timed("open", 10);
            Click(window, "SongsSection");
            Timed("show the songs", 3);
            Assert.Equal((count, "1000 songs"), (songs.Rows.Count, songs.CountText));

            // Only the rows in view exist, wherever the list is scrolled to.
            ItemsControl rows = window.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "SoundRows");
            string[] Titles() => rows.GetVisualDescendants().OfType<TextBox>().Where(b => AutomationProperties.GetName(b) == "Title" && b.IsEffectivelyVisible).Select(b => b.Text!).ToArray();
            Assert.InRange(Titles().Length, 5, 60);
            Assert.Contains(songs.Rows[0].Title, Titles());
            ScrollViewer scroll = rows.FindAncestorOfType<ScrollViewer>()!;
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            Timed("scroll to the end", 2);
            Assert.InRange(Titles().Length, 5, 60);
            Assert.Contains(songs.Rows[count - 1].Title, Titles());
            scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
            Timed("scroll to the middle", 2);
            Assert.InRange(Titles().Length, 5, 60);
            Assert.False(station.HasUnsavedChanges);        // rows that are drawn again write nothing back

            Click(window, "SortOneHeader");
            Timed("sort by title", 2);
            Assert.Equal(("Song 000", "Song 999"), (songs.View.First().Title, songs.View.Last().Title));
            Click(window, "SortLengthHeader");
            Click(window, "SortLengthHeader");
            Timed("sort by length", 2);
            Assert.Equal(songs.Rows[count - 1], songs.View.First());
            songs.Search = "GROUP07";
            Timed("search", 2);
            Assert.Equal((25, "25 of 1000"), (songs.View.Count(), songs.CountText));
            Assert.InRange(Titles().Length, 5, 25);
            Picture(window, "editor-songs-long", all: true);
            songs.Search = "";
            Timed("clear the search", 2);
            Assert.False(station.HasUnsavedChanges);

            // A change is checked without the app standing still for it.
            songs.Rows[500].Artist = "";
            Timed("type", 1);
            await station.Settle();
            Timed("check", 5);
            Assert.Contains(station.Problems, p => p.Contains("1 of 1000 need a look"));
            Assert.True(station.Save());
            Timed("save", 5);
            if (Environment.GetEnvironmentVariable("ACROL_SCREENSHOTS") is { Length: > 0 } pictures) File.WriteAllLines(Path.Combine(pictures, "long-list-times.txt"), times);
            window.Close();
            return true;        // with a result, the session waits for all of it
        }, CancellationToken.None);
    }

    /// <summary>The row of a station, what its menu does, and the editor on a computer without ffmpeg.</summary>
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

            ClickCalled(window, "Night Drive FM");      // the row opens the station
            await Until(() => model.OnEditor && model.Maker.Station is { IsReady: true } && !model.Dialog.IsOpen);
            StationEditor station = model.Maker.Station!;
            Assert.True(station.IsCopy && station.Current == station.Songs);
            Picture(window, "edit-copy", all: true);

            Click(window, "ClipsSection");
            Picture(window, "edit-clips");
            Click(window, "AdvertsSection");
            Assert.Equal(station.Lists[3], station.Shown);
            station.RemoveAllCommand.Execute(null);
            Assert.Empty(station.Lists[3].Rows);
            Picture(window, "edit-removed-all");
            Click(window, "ToastButton");       // Undo
            Assert.Equal((2, false), (station.Lists[3].Rows.Count, model.Toasts.IsOpen));
            ClickCalled(window, "Remove");
            Assert.Equal(("Undo", 1), (model.Toasts.Current!.ActionText, station.Lists[3].Rows.Count));
            station.RemoveAllCommand.Execute(null);
            Click(window, "AddFirstButton");       // nothing to pick, so nothing to say
            Assert.False(model.Dialog.IsOpen);
            Picture(window, "edit-no-adverts");
            await station.Flush();

            Click(window, "BuildButton");
            await Until(() => station.IsBuilt && model.Stations.Any(s => s.CanRestore) && !model.IsReading);
            Picture(window, "edit-built");
            ClickCalled(window, "Back");
            Assert.True(model.OnStations);
            Picture(window, "edit-put-back", all: true);

            model.Stations.Single(s => s.CanRestore).RestoreCommand!.Execute(null);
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
            Picture(window, "real-songs", all: true);
            Click(window, "ClipsSection");
            Picture(window, "real-clips");
            Click(window, "IdentitySection");
            station.IconLevel = 0.55;
            Picture(window, "real-identity", all: true);
            Click(window, "BuildButton");
            await Until(() => (station.IsBuilt || model.Dialog.IsOpen && !model.Dialog.IsWaiting) && !model.IsReading, seconds: 120);
            if (model.Dialog.IsOpen) Click(window, "YesButton");
            await Until(() => station.IsBuilt && model.Stations.Count == 1);
            Picture(window, "real-built");
            ClickCalled(window, "Back");
            Picture(window, "real-added", all: true);
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    /// <summary>Tab walks through everything that can be used on the page, in reading order, and shows where it is.</summary>
    [Fact]
    public async Task Every_page_works_with_the_keyboard_alone()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(async () =>
        {
            Packs.Write(Stations, "one", "Night Drive FM");
            var window = new MainWindow();
            var model = new MainViewModel([new FakeBackend(Stations)], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform(), Path.Combine(_root, "projects"));
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && !model.IsReading);

            List<Control> Walk()
            {
                var seen = new List<Control>();
                for (int i = 0; i < 60; i++)
                {
                    window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                    window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    if (window.FocusManager?.GetFocusedElement() is not Control now || seen.Contains(now)) break;
                    seen.Add(now);
                }
                return seen;
            }
            void Reaches(string page, params string[] names)
            {
                List<Control> seen = Walk();
                string[] found = [.. seen.Select(c => c.Name ?? AutomationProperties.GetName(c) ?? "").Where(n => n.Length > 0)];
                foreach (string name in names) Assert.True(found.Contains(name), $"{page}: Tab does not reach {name}. It reaches {string.Join(", ", found)}");
                Assert.Equal(names, found.Where(names.Contains));      // and in the order of reading
                var reachable = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable).ToList();
                Assert.All(reachable, b => Assert.True(seen.Contains(b), $"{page}: Tab does not reach {b.Name ?? AutomationProperties.GetName(b) ?? b.Content}"));
            }

            model.GoToCommand.Execute(Page.Stations);
            Dispatcher.UIThread.RunJobs();
            Reaches("Stations", "StationsTab", "SetupTab", "SettingsTab", "StoryModeButton", "AddButton", "NewStationButton", "MoreButton", "Night Drive FM", "UpdateButton");
            Control row = window.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Night Drive FM");
            row.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(row, window.FocusManager?.GetFocusedElement());
            Assert.NotNull(row.FocusAdorner);                           // the ring that shows where the keyboard is
            Picture(window, "keyboard-row", all: true);

            model.GoToCommand.Execute(Page.Setup);
            Dispatcher.UIThread.RunJobs();
            Reaches("Setup", "SetupTab", "CheckAgainButton");
            model.GoToCommand.Execute(Page.Settings);
            Dispatcher.UIThread.RunJobs();
            Reaches("Settings", "SettingsTab", "StoryModeButton", "ChooseStationsButton", "ThemeBox");

            // A question keeps the keyboard to itself: Enter says yes, Esc says no.
            model.GoToCommand.Execute(Page.Stations);
            _ = model.UpdateCommand.ExecuteAsync(null);
            await Until(() => model.Dialog.IsOpen && model.Dialog.Yes != null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("YesButton", (window.FocusManager?.GetFocusedElement() as Control)?.Name);
            Picture(window, "keyboard-question", all: true);
            Assert.All(Walk(), c => Assert.Contains(c.Name, new[] { "NoButton", "YesButton", "ChangesButton" }));
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            await Until(() => !model.Dialog.IsOpen);

            window.Close();
            return true;
        }, CancellationToken.None);
    }
}
