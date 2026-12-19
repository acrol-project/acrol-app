using Acrol.App.Backends;
using Acrol.App.ViewModels;
using Acrol.App.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Acrol.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}

public sealed class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        UseAccent();
    }

    /// <summary>Gives the Fluent theme's own controls the accent of the design system, which is named once, in Design/Tokens.axaml.</summary>
    public void UseAccent()
    {
        FluentTheme fluent = Styles.OfType<FluentTheme>().Single();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            if (Resources.TryGetResource("Color.Accent", variant, out object? found) && found is Color accent) fluent.Palettes[variant] = new ColorPaletteResources { Accent = accent };
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // While developing, the game tools can be somewhere else.
            if (desktop.Args is ["--gallery"])
            {
                desktop.MainWindow = new GalleryWindow();
                base.OnFrameworkInitializationCompleted();
                return;
            }
            string tools = desktop.Args is ["--tools", var folder] ? folder : AppContext.BaseDirectory;
            var window = new MainWindow();
            window.DataContext = new MainViewModel(Backend.FindAll(tools), AppSettings.Load(AppSettings.DefaultFile), new WindowPlatform(window),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ACROL", "projects"));
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
