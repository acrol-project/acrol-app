using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Acrol.App.Design;
using Avalonia.Media;
using Xunit;

namespace Acrol.App.Tests;

/// <summary>The accent can be any colour, such as the one of Windows. Whatever it is, the app must stay readable.</summary>
public sealed class AccentTests
{
    private static string Tokens([CallerFilePath] string here = "") => File.ReadAllText(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Acrol.App", "Design", "Tokens.axaml")));

    /// <summary>The colours of one theme, as Design/Tokens.axaml names them.</summary>
    private static Func<string, Color> Theme(bool dark)
    {
        string part = Regex.Match(Tokens(), $"<ResourceDictionary x:Key=\"{(dark ? "Dark" : "Light")}\">(.*?)</ResourceDictionary>", RegexOptions.Singleline).Groups[1].Value;
        return name => Regex.Match(part, $"<SolidColorBrush x:Key=\"{Regex.Escape(name)}\" Color=\"(#\\w+)\"") is { Success: true } m ? Color.Parse(m.Groups[1].Value) : throw new InvalidOperationException(name);
    }

    private static Accents.Family Make(Color seed, bool dark)
    {
        Func<string, Color> token = Theme(dark);
        return Accents.Make(seed, dark, token("Surface.Window"), token("Surface.Card"), token("Surface.Inverse"));
    }

    public static TheoryData<string> Seeds()
    {
        var seeds = new TheoryData<string>();
        for (int hue = 0; hue < 360; hue += 15)
        {
            seeds.Add(new HslColor(1, hue, 0.8, 0.5).ToRgb().ToString());       // vivid
            seeds.Add(new HslColor(1, hue, 0.35, 0.75).ToRgb().ToString());     // pale
            seeds.Add(new HslColor(1, hue, 1, 0.2).ToRgb().ToString());         // deep
        }
        foreach (string odd in new[] { "#FFFFFF", "#000000", "#808080", "#FFFF00", "#0078D4", "#FFB900", "#E81123" }) seeds.Add(odd);
        foreach ((_, _, Color colour) in Accents.Choices) seeds.Add(colour.ToString());
        return seeds;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_colour_gives_shades_that_can_be_read(string seed)
    {
        foreach (bool dark in new[] { false, true })
        {
            Func<string, Color> token = Theme(dark);
            Accents.Family f = Make(Color.Parse(seed), dark);
            void Check(string what, Color front, Color back, double needed) =>
                Assert.True(Accents.Contrast(front, back) >= needed, $"{seed}, {(dark ? "dark" : "light")}: {what} is {Accents.Contrast(front, back):0.00} to 1 ({front} on {back}), needs {needed}");

            foreach (Color button in new[] { f.Accent, f.Hover, f.Pressed }) Check("the text of the main button", f.OnAccent, button, 4.5);
            foreach (string surface in new[] { "Surface.Window", "Surface.Card" })
            {
                Check("accent text on " + surface, f.Text, token(surface), 4.5);
                Check("the accent as a shape on " + surface, f.Accent, token(surface), 3);
                Check("tick boxes and sliders on " + surface, f.Fluent, token(surface), 3);
            }
            Check("accent text on its tint", f.Text, f.Back, 4.5);
            Check("the link in a toast", f.OnInverse, token("Surface.Inverse"), 4.5);
            Check("the keyboard's ring on the tint", token("Focus.Outer"), f.Back, 3);
            Check("the keyboard's ring on the main button", token("Focus.Inner"), f.Accent, 3);
        }
    }

    [Fact]
    public void A_colour_keeps_its_hue()
    {
        foreach (bool dark in new[] { false, true })
        {
            Accents.Family f = Make(Color.Parse("#C43A8B"), dark);
            foreach (Color shade in new[] { f.Accent, f.Hover, f.Pressed, f.Back, f.Text, f.OnInverse }) Assert.InRange(shade.ToHsl().H, 318, 332);
        }
    }

    /// <summary>Tokens.axaml is what the app looks like before any accent is asked for, and what the other tests read.</summary>
    [Fact]
    public void The_tokens_hold_the_shades_of_the_fallback_colour()
    {
        Assert.Equal("violet", Accents.Choices[0].Key);
        var wrong = new List<string>();
        foreach (bool dark in new[] { false, true })
        {
            Func<string, Color> token = Theme(dark);
            Accents.Family f = Make(Accents.Fallback, dark);
            foreach ((string name, Color colour) in f.Tokens)
                if (token(name) != colour) wrong.Add($"{(dark ? "Dark" : "Light")} {name}: #{colour.R:X2}{colour.G:X2}{colour.B:X2}");
            string part = Regex.Match(Tokens(), $"<ResourceDictionary x:Key=\"{(dark ? "Dark" : "Light")}\">(.*?)</ResourceDictionary>", RegexOptions.Singleline).Groups[1].Value;
            string fluent = $"#{f.Fluent.R:X2}{f.Fluent.G:X2}{f.Fluent.B:X2}";
            if (!part.Contains($"<Color x:Key=\"Color.Accent\">{fluent}</Color>")) wrong.Add($"{(dark ? "Dark" : "Light")} Color.Accent: {fluent}");
        }
        Assert.True(wrong.Count == 0, "Design/Tokens.axaml should say:\n" + string.Join("\n", wrong));
    }
}
