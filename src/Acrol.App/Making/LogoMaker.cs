using SkiaSharp;

namespace Acrol.App.Making;

/// <summary>Makes a station's two pictures, the logo and the one-colour wheel icon, from any picture.</summary>
public static class LogoMaker
{
    private const int LogoSize = 512, IconSize = 128, MaxSide = 12000;
    private const double Softness = 0.06;       // how gradually the icon goes from black to white

    /// <summary>Opens a picture, turned the way its camera says. Null when it is not one.</summary>
    public static SKBitmap? Open(string file)
    {
        try
        {
            using SKCodec? codec = SKCodec.Create(file);
            if (codec == null || codec.Info.Width > MaxSide || codec.Info.Height > MaxSide) return null;
            using SKBitmap? raw = SKBitmap.Decode(codec);
            if (raw == null) return null;
            int turn = codec.EncodedOrigin switch { SKEncodedOrigin.BottomRight => 180, SKEncodedOrigin.RightTop => 90, SKEncodedOrigin.LeftBottom => 270, _ => 0 };
            var result = new SKBitmap(turn % 180 == 0 ? raw.Width : raw.Height, turn % 180 == 0 ? raw.Height : raw.Width, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(result);
            canvas.Clear(SKColors.Transparent);
            canvas.Translate(result.Width / 2f, result.Height / 2f);
            canvas.RotateDegrees(turn);
            canvas.DrawBitmap(raw, -raw.Width / 2f, -raw.Height / 2f);
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Makes the square logo.</summary>
    /// <param name="zoom">1 fills the square and cuts off what sticks out. Less shows more of the picture.</param>
    public static SKBitmap Logo(SKBitmap picture, double zoom)
    {
        var logo = new SKBitmap(LogoSize, LogoSize, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(logo);
        canvas.Clear(Background(picture));
        float scale = (float)(zoom * LogoSize / Math.Min(picture.Width, picture.Height)), w = picture.Width * scale, h = picture.Height * scale;
        using SKImage image = SKImage.FromBitmap(picture);
        canvas.DrawImage(image, SKRect.Create((LogoSize - w) / 2, (LogoSize - h) / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return logo;
    }

    /// <summary>Makes the small logo from the square one.</summary>
    public static SKBitmap Small(SKBitmap logo)
    {
        var small = new SKBitmap(IconSize, IconSize, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(small);
        canvas.Clear(SKColors.Transparent);
        using SKImage image = SKImage.FromBitmap(logo);
        canvas.DrawImage(image, SKRect.Create(IconSize, IconSize), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return small;
    }

    /// <summary>What shows around and through a picture: its own corners when they are alike, else black, or white behind a dark transparent one.</summary>
    private static SKColor Background(SKBitmap picture)
    {
        SKColor[] corners = [picture.GetPixel(0, 0), picture.GetPixel(picture.Width - 1, 0), picture.GetPixel(0, picture.Height - 1), picture.GetPixel(picture.Width - 1, picture.Height - 1)];
        if (corners.All(c => c.Alpha == 255))
        {
            static int Spread(IEnumerable<byte> values) => values.Max() - values.Min();
            bool alike = Spread(corners.Select(c => c.Red)) < 24 && Spread(corners.Select(c => c.Green)) < 24 && Spread(corners.Select(c => c.Blue)) < 24;
            return alike ? corners[0] : SKColors.Black;
        }
        double light = 0, solid = 0;
        for (int y = 0; y < picture.Height; y += Math.Max(1, picture.Height / 64))
            for (int x = 0; x < picture.Width; x += Math.Max(1, picture.Width / 64))
            {
                SKColor c = picture.GetPixel(x, y);
                light += Light(c) * c.Alpha;
                solid += c.Alpha;
            }
        return solid > 0 && light / solid < 0.3 ? SKColors.White : SKColors.Black;
    }

    private static double Light(SKColor c) => (2 * c.Red + 5 * c.Green + c.Blue) / (8 * 255.0);

    private static double[] Lights(SKBitmap logo) => [.. logo.Pixels.Select(Light)];

    private static double FromMiddle(int i) => Math.Sqrt(Math.Pow((i % LogoSize + 0.5) / LogoSize - 0.5, 2) + Math.Pow((i / LogoSize + 0.5) / LogoSize - 0.5, 2));

    /// <summary>Finds the level that best parts light from dark, and which of the two is the background.</summary>
    public static (double Level, bool Inverted) Suggest(SKBitmap logo)
    {
        double[] light = Lights(logo);
        var count = new double[256];
        foreach (double l in light) count[(int)(l * 255)]++;
        double all = light.Length, sum = count.Select((n, i) => n * i).Sum(), below = 0, belowSum = 0, best = -1;
        int first = 128, last = 128;
        for (int i = 0; i < 255; i++)
        {
            below += count[i];
            belowSum += count[i] * i;
            if (below == 0 || below == all) continue;
            double apart = belowSum / below - (sum - belowSum) / (all - below), score = below * (all - below) * apart * apart;
            if (score > best * 1.000001) (best, first) = (score, i);
            if (score >= best * 0.999999) last = i;
        }
        double level = Math.Clamp((first + last + 1) / 2.0 / 255, 0.05, 0.95);       // the middle of a gap, when there is one
        var edge = light.Where((_, i) => FromMiddle(i) is > 0.4 and < 0.48).ToList();
        return (level, edge.Count(l => l > level) > edge.Count / 2);
    }

    /// <summary>Makes the round wheel icon: the light parts become white, or the dark ones.</summary>
    public static SKBitmap Icon(SKBitmap logo, double level, bool inverted)
    {
        const int step = LogoSize / IconSize;
        double[] light = Lights(logo);
        var cover = new double[IconSize * IconSize];
        for (int i = 0; i < light.Length; i++)
        {
            double on = Math.Clamp((light[i] - level) / Softness + 0.5, 0, 1);
            if (inverted) on = 1 - on;
            if (FromMiddle(i) < 0.485) cover[i / LogoSize / step * IconSize + i % LogoSize / step] += on / (step * step);
        }
        var icon = new SKBitmap(IconSize, IconSize, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        icon.Pixels = [.. cover.Select(c => SKColors.White.WithAlpha((byte)Math.Round(255 * c)))];
        return icon;
    }

    public static byte[] Png(SKBitmap picture)
    {
        using SKData data = picture.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
