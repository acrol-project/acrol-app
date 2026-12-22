using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Acrol.App.Design;

/// <summary>
/// The accent colour of the app: the main action, what is selected, "something for you to do". It can be any colour, such as the one
/// of Windows, so its shades are worked out here, each as light or dark as it must be to be read on what is behind it.
/// Design/Tokens.axaml holds the shades of <see cref="Fallback"/>, for when nothing else was asked for; a test keeps the two the same.
/// </summary>
public static class Accents
{
    /// <summary>The colours to choose from in Settings, besides the one of Windows.</summary>
    public static readonly IReadOnlyList<(string Key, string Name, Color Colour)> Choices =
    [
        ("violet", "Violet", Color.Parse("#6B4FD8")),
        ("blue", "Blue", Color.Parse("#1558C0")),
        ("teal", "Teal", Color.Parse("#0E7C86")),
        ("green", "Green", Color.Parse("#2E8540")),
        ("pink", "Pink", Color.Parse("#C43A8B"))
    ];

    /// <summary>Used when Windows has no accent colour to give.</summary>
    public static Color Fallback => Choices[0].Colour;

    /// <summary>Every shade of one accent, for one theme. The names are those of the tokens.</summary>
    public sealed record Family(Color Accent, Color Hover, Color Pressed, Color Back, Color Text, Color OnAccent, Color OnInverse, Color Fluent)
    {
        public IEnumerable<(string Token, Color Colour)> Tokens =>
        [
            ("Accent", Accent), ("Accent.Hover", Hover), ("Accent.Pressed", Pressed), ("Accent.Back", Back), ("Accent.Text", Text),
            ("Text.OnAccent", OnAccent), ("Accent.OnInverse", OnInverse)
        ];
    }

    // Text needs 4.5 to 1 with what is behind it, shapes 3 to 1 (WCAG 2.1 AA). A little more is asked for, to be clear of rounding.
    // Accent text on a tint of the accent is given more, 7 to 1: it is small, and both colours have the same hue.
    private const double ForText = 4.6, ForShapes = 3.1, OnTint = 7;

    /// <summary>Works out the shades of a colour for the light or the dark theme, given that theme's surfaces.</summary>
    /// <param name="seed">Any colour. Its hue and how vivid it is are kept; how light it is, is not.</param>
    public static Family Make(Color seed, bool dark, Color window, Color card, Color inverse)
    {
        HslColor hsl = seed.ToHsl();
        double h = hsl.H, s = Math.Min(hsl.S, 0.9);
        Color Shade(double sat, double light) => new HslColor(1, h, Math.Min(s, sat), Math.Clamp(light, 0, 1)).ToRgb();
        Color Seek(double sat, double from, double step, Func<Color, bool> fits)
        {
            for (double l = from; l is >= 0 and <= 1; l += step)
                if (Shade(sat, l) is var c && fits(c)) return c;
            return step < 0 ? Colors.Black : Colors.White;
        }
        double Light(Color c) => c.ToHsl().L;

        if (!dark)
        {
            // White text on the accent; the accent as text on a tint of itself.
            Color accent = Seek(1, Math.Min(hsl.L, 0.55), -0.01, c => Contrast(Colors.White, c) >= ForText && Contrast(c, window) >= ForShapes);
            Color back = Shade(0.8, 0.94);
            Color text = Seek(1, Light(accent), -0.01, c => Contrast(c, back) >= OnTint);
            return new Family(accent, Shade(1, Light(accent) - 0.05), Shade(1, Light(accent) - 0.1), back, text, Colors.White,
                Seek(1, 0.6, 0.01, c => Contrast(c, inverse) >= ForText), accent);
        }
        else
        {
            // Dark text on a light accent; the accent as light text on a deep shade of itself.
            Color onAccent = Shade(0.6, 0.12);
            Color pressed = Seek(1, Math.Max(hsl.L, 0.55), 0.01, c => Contrast(c, onAccent) >= ForText && Contrast(c, card) >= ForShapes);
            Color back = Shade(0.7, 0.21);
            Color text = Seek(0.8, 0.7, 0.01, c => Contrast(c, back) >= OnTint && Contrast(c, card) >= ForText);
            return new Family(Shade(1, Light(pressed) + 0.05), Shade(1, Light(pressed) + 0.1), pressed, back, text, onAccent,
                Seek(1, 0.5, -0.01, c => Contrast(c, inverse) >= ForText), Seek(1, 0.6, 0.01, c => Contrast(c, card) >= ForShapes));
        }
    }

    /// <summary>How well two colours can be told apart, from 1 to 21, as WCAG defines it.</summary>
    public static double Contrast(Color a, Color b)
    {
        static double Part(byte v) => v / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        static double Luminance(Color c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        (double la, double lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The colour a setting stands for: one of the choices, or the accent of Windows when the setting is empty or unknown.</summary>
    public static Color Of(string? setting, Application app)
    {
        foreach ((string key, _, Color colour) in Choices)
            if (key == setting) return colour;
        return app.PlatformSettings?.GetColorValues().AccentColor1 is { A: > 0 } windows ? windows : Fallback;
    }

    /// <summary>Gives the whole app an accent, in both themes, the Fluent theme's own controls (tick boxes, sliders) included.</summary>
    public static void Apply(Application app, Color seed)
    {
        FluentTheme? fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Color Token(string key) => app.Resources.TryGetResource(key, variant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;
            Family family = Make(seed, variant == ThemeVariant.Dark, Token("Surface.Window"), Token("Surface.Card"), Token("Surface.Inverse"));
            // What is named here is found before what Tokens.axaml says under the same name.
            var shades = new ResourceDictionary();
            foreach ((string token, Color colour) in family.Tokens) shades[token] = new ImmutableSolidColorBrush(colour);
            shades["Color.Accent"] = family.Fluent;
            app.Resources.ThemeDictionaries[variant] = shades;
            if (fluent != null) fluent.Palettes[variant] = new ColorPaletteResources { Accent = family.Fluent };
        }
    }
}
