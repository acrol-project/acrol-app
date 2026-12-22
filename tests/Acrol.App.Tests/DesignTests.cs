using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Acrol.App.Views;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Acrol.App.Tests;

/// <summary>Keeps the design system honest. Set ACROL_SCREENSHOTS to a folder to see the gallery.</summary>
[Collection("Window")]     // one at a time: there is only one application
public sealed partial class DesignTests
{
    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Acrol.App"));

    private static readonly int[] Steps = [0, 4, 8, 12, 16, 24, 32, 48];

    [GeneratedRegex(@"\b(Margin|Padding|Spacing|ColumnSpacing|RowSpacing|ItemSpacing|LineSpacing)=""([^""{]*)""")]
    private static partial Regex Space();

    [GeneratedRegex(@"\b(Background|Foreground|BorderBrush|Fill|Stroke|Color)=""(?!Transparent"")([^""{]*)""")]
    private static partial Regex Colour();

    [GeneratedRegex(@"\b(FontSize|FontFamily|CornerRadius)=""[^""{]*""")]
    private static partial Regex Size();

    /// <summary>A page that names its own colour or size is a page that the next change of the system misses.</summary>
    [Fact]
    public void Views_take_every_colour_size_and_space_from_the_design_system()
    {
        var wrong = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(Source(), "Views"), "*.axaml"))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string place = $"{Path.GetFileName(file)}:{i + 1}";
                foreach (Match m in Colour().Matches(lines[i])) wrong.Add($"{place} names a colour: {m.Value}");
                foreach (Match m in Size().Matches(lines[i])) wrong.Add($"{place} names a size: {m.Value}");
                foreach (Match m in Space().Matches(lines[i]))
                    if (m.Groups[2].Value.Split(',', ' ').Any(n => !Steps.Contains(Math.Abs(int.TryParse(n, out int step) ? step : -1)))) wrong.Add($"{place} is off the spacing steps: {m.Value}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    private static double Light(string colour)
    {
        static double Part(int c) => c / 255.0 is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        int rgb = int.Parse(colour[^6..], NumberStyles.HexNumber);
        return 0.2126 * Part(rgb >> 16) + 0.7152 * Part(rgb >> 8 & 255) + 0.0722 * Part(rgb & 255);
    }

    private static double Contrast(string a, string b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);

    public static TheoryData<string, string, double> Pairs()
    {
        var pairs = new TheoryData<string, string, double>();
        void Text(string text, params string[] backs) { foreach (string back in backs) pairs.Add(text, back, 4.5); }
        void Shape(string shape, params string[] backs) { foreach (string back in backs) pairs.Add(shape, back, 3); }
        Text("Text.Primary", "Surface.Window", "Surface.Rail", "Surface.Card", "Surface.CardHover", "Surface.CardPressed");
        Text("Text.Muted", "Surface.Window", "Surface.Rail", "Surface.Card", "Neutral.Back");
        Text("Text.OnAccent", "Accent", "Accent.Hover", "Accent.Pressed");
        Text("Accent.Text", "Accent.Back", "Surface.Window", "Surface.Card");
        Text("Good.Text", "Good.Back");
        Text("Warn.Text", "Warn.Back");
        Text("Bad.Text", "Bad.Back", "Surface.Window", "Surface.Card");
        Text("Neutral.Text", "Neutral.Back");
        Text("Text.OnBad", "Bad.Solid", "Bad.SolidHover");
        Text("Text.OnInverse", "Surface.Inverse");
        Text("Accent.OnInverse", "Surface.Inverse");
        foreach (string shape in new[] { "Line.Control", "Good.Icon", "Warn.Icon", "Bad.Icon", "Neutral.Icon", "Accent" }) Shape(shape, "Surface.Window", "Surface.Card");
        Shape("Neutral.Icon", "Surface.Rail");
        Shape("Focus.Outer", "Surface.Window", "Surface.Rail", "Surface.Card", "Accent.Back");
        Shape("Focus.Inner", "Accent", "Surface.Inverse", "Bad.Solid");
        Shape("Good.Icon", "Good.Back");
        Shape("Warn.Icon", "Warn.Back");
        Shape("Bad.Icon", "Bad.Back");
        return pairs;
    }

    /// <summary>Text needs a contrast of 4.5 to 1 with what is behind it, icons and the edges of boxes 3 to 1 (WCAG 2.1 AA).</summary>
    [Theory]
    [MemberData(nameof(Pairs))]
    public void Colours_can_be_told_apart_in_both_themes(string front, string back, double needed)
    {
        string tokens = File.ReadAllText(Path.Combine(Source(), "Design", "Tokens.axaml"));
        foreach (string theme in new[] { "Light", "Dark" })
        {
            string part = Regex.Match(tokens, $"<ResourceDictionary x:Key=\"{theme}\">(.*?)</ResourceDictionary>", RegexOptions.Singleline).Groups[1].Value;
            string Colour(string name) => Regex.Match(part, $"<SolidColorBrush x:Key=\"{Regex.Escape(name)}\" Color=\"(#\\w+)\"") is { Success: true } m ? m.Groups[1].Value : throw new InvalidOperationException($"{theme} has no {name}");
            double contrast = Contrast(Colour(front), Colour(back));
            Assert.True(contrast >= needed, $"{theme}: {front} on {back} is {contrast:0.00} to 1, needs {needed}");
        }
    }

    /// <summary>Every button that is only an icon says what it does, for the tooltip and for screen readers.</summary>
    internal static void EveryIconButtonHasAName(Visual root)
    {
        foreach (Button button in root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("icon")))
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)), $"An icon button has no name: {button.Name ?? button.Command?.ToString() ?? "?"}");
    }

    [Fact]
    public async Task The_gallery_shows_every_component_in_both_themes()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(() =>
        {
            foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                Application.Current!.RequestedThemeVariant = theme;
                var window = new Window { Width = 1100, Height = 1560, Content = new GalleryView() };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                EveryIconButtonHasAName(window);
                using WriteableBitmap? frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (Environment.GetEnvironmentVariable("ACROL_SCREENSHOTS") is { Length: > 0 } folder)
                    frame.Save(Path.Combine(folder, $"gallery-{theme.Key.ToString()!.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                window.Close();
            }
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>The accent can change while the app is open: Settings, or Windows itself. Everything that shows it follows.</summary>
    [Fact]
    public async Task Another_accent_reaches_every_control_at_once()
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
        await session.Dispatch(() =>
        {
            Application app = Application.Current!;
            foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = theme;
                var main = new Button { Classes = { "primary" }, Content = "Build" };
                var tick = new CheckBox { IsChecked = true };
                var window = new Window { Width = 1100, Height = 1560, Content = new GalleryView() };
                var small = new Window { Width = 300, Height = 120, Content = new StackPanel { Children = { main, tick } } };
                window.Show();
                small.Show();
                Dispatcher.UIThread.RunJobs();
                Avalonia.Media.Color Background() => ((Avalonia.Media.ISolidColorBrush)main.Background!).Color;
                Avalonia.Media.Color before = Background();

                foreach ((string name, string colour) in new[] { ("windows-blue", "#0078D4"), ("yellow", "#FFB900"), ("pink", "#C43A8B") })
                {
                    Design.Accents.Apply(app, Avalonia.Media.Color.Parse(colour));
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(app.Resources.TryGetResource("Accent", theme, out object? accent));
                    Assert.Equal(((Avalonia.Media.ISolidColorBrush)accent!).Color, Background());
                    Assert.NotEqual(before, Background());
                    Assert.True(app.Resources.TryGetResource("Color.Accent", theme, out object? fluent));
                    Assert.True(small.TryFindResource("SystemAccentColor", theme, out object? system));       // what tick boxes and sliders use
                    Assert.Equal(fluent, system);
                    using WriteableBitmap? frame = window.CaptureRenderedFrame();
                    if (frame != null && Environment.GetEnvironmentVariable("ACROL_SCREENSHOTS") is { Length: > 0 } folder)
                        frame.Save(Path.Combine(folder, $"accent-{name}-{theme.Key.ToString()!.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                }
                // And back to the one the app starts with.
                Design.Accents.Apply(app, Design.Accents.Fallback);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(before, Background());
                window.Close();
                small.Close();
            }
            app.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
