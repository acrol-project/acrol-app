using Acrol.App.Backends;
using Acrol.App.ViewModels;
using Acrol.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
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
            var backend = new FakeBackend(Stations) { LoaderFound = false };
            backend.InGame["one"] = "Night Drive FM";
            backend.InGame["three"] = "Desert Talk";
            var window = new MainWindow();
            var model = new MainViewModel([backend], AppSettings.Load(Path.Combine(_root, "app.json")), new FakePlatform());
            window.DataContext = model;
            window.Show();
            window.Activate();
            await Until(() => model.Report != null && model.IsIdle);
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
            await Until(() => model.IsIdle && !model.Dialog.IsOpen);
            Assert.Equal(2, backend.InGame.Count);

            var copied = new TaskCompletionSource();
            backend.WhileChanging = () => copied.Task;
            Click(window, "UpdateButton");
            await Until(() => model.Dialog.IsOpen && !model.Dialog.IsWaiting);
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
}
