using Acrol.App.Backends;
using Acrol.App.ViewModels;
using Acrol.App.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Acrol.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // While developing, the game tools can be somewhere else.
            string tools = desktop.Args is ["--tools", var folder] ? folder : AppContext.BaseDirectory;
            var window = new MainWindow();
            window.DataContext = new MainViewModel(Backend.FindAll(tools), AppSettings.Load(AppSettings.DefaultFile), new WindowPlatform(window),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ACROL", "projects"));
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
