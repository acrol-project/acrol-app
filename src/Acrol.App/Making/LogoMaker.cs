using Acrol.Core.Images;
using SkiaSharp;

namespace Acrol.App.Making;

/// <summary>What is behind a picture that does not fill the square.</summary>
public enum Backdrop { Automatic, Black, White }

/// <summary>How a picture sits in the square of the logo.</summary>
/// <param name="ScaleX">1 fills the square and cuts off what sticks out. Less shows more of the picture, more shows less.</param>
/// <param name="ScaleY">As <paramref name="ScaleX"/>, for the height. Different from it, the picture is stretched.</param>
/// <param name="OffsetX">From -1, to the left, to 1, to the right. 0 is the middle.</param>
/// <param name="OffsetY">From -1, up, to 1, down.</param>
/// <param name="FlipX">Mirrored, left to right, as it shows after turning.</param>
/// <param name="FlipY">Upside down.</param>
/// <param name="Angle">Turned to the right by this many degrees, from -180 to 180.</param>
public readonly record struct Placement(double ScaleX, double ScaleY, double OffsetX, double OffsetY, bool FlipX, bool FlipY, double Angle, Backdrop Backdrop)
{
    /// <summary>In the middle, filling the square, as it is.</summary>
    public static Placement Centred { get; } = new(1, 1, 0, 0, false, false, 0, Backdrop.Automatic);
}

/// <summary>Makes a station's pictures, the logo and the wheel icon, from any picture.</summary>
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

    /// <summary>Makes the square logo, with the picture in the middle.</summary>
    /// <param name="zoom">1 fills the square and cuts off what sticks out. Less shows more of the picture.</param>
    public static SKBitmap Logo(SKBitmap picture, double zoom = 1) => Logo(picture, Placement.Centred with { ScaleX = zoom, ScaleY = zoom });

    /// <summary>Makes the square logo.</summary>
    public static SKBitmap Logo(SKBitmap picture, Placement place)
    {
        var logo = new SKBitmap(LogoSize, LogoSize, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(logo);
        canvas.Clear(place.Backdrop switch { Backdrop.Black => SKColors.Black, Backdrop.White => SKColors.White, _ => Background(picture) });
        // Turned, the picture keeps its size: it takes the room of the upright box around it.
        double turn = place.Angle * Math.PI / 180, across = Math.Abs(Math.Cos(turn)), along = Math.Abs(Math.Sin(turn));
        double wide = picture.Width * across + picture.Height * along, high = picture.Width * along + picture.Height * across;
        double fill = (double)LogoSize / Math.Min(picture.Width, picture.Height);
        double sx = fill * place.ScaleX, sy = fill * place.ScaleY;
        // All the way to a side shows the picture's far edge; a picture no larger than the square moves by half the square.
        static double Reach(double size) => Math.Max(Math.Abs(size - LogoSize), LogoSize) / 2;
        canvas.Translate((float)(LogoSize / 2.0 + place.OffsetX * Reach(wide * sx)), (float)(LogoSize / 2.0 + place.OffsetY * Reach(high * sy)));
        canvas.Scale((float)(place.FlipX ? -sx : sx), (float)(place.FlipY ? -sy : sy));
        canvas.RotateDegrees((float)place.Angle);
        using SKImage image = SKImage.FromBitmap(picture);
        canvas.DrawImage(image, SKRect.Create(-picture.Width / 2f, -picture.Height / 2f, picture.Width, picture.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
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

    /// <summary>
    /// The small logo as a radio wheel that draws flat shapes shows it: round, in a few flat colours. GTA V does; its
    /// tool reduces the picture with the same code, so this is what the player will see.
    /// </summary>
    public static SKBitmap FlatIcon(SKBitmap small)
    {
        var rgb = new byte[IconSize * IconSize * 3];
        SKColor[] pixels = small.Pixels;
        for (int i = 0; i < pixels.Length; i++)
        {
            SKColor c = pixels[i];      // what is transparent shows black, as in the game
            (rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]) = ((byte)(c.Red * c.Alpha / 255), (byte)(c.Green * c.Alpha / 255), (byte)(c.Blue * c.Alpha / 255));
        }
        FlatColours.Picture flat = FlatColours.Reduce(rgb, IconSize);
        var icon = new SKBitmap(IconSize, IconSize, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        icon.Pixels = [.. flat.Index.Select((index, i) =>
        {
            FlatColours.Rgb c = flat.Colours[index];
            double x = i % IconSize + 0.5 - IconSize / 2.0, y = i / IconSize + 0.5 - IconSize / 2.0;
            return new SKColor(c.R, c.G, c.B, (byte)Math.Round(255 * Math.Clamp(IconSize / 2.0 - Math.Sqrt(x * x + y * y), 0, 1)));
        })];
        return icon;
    }

    public static byte[] Png(SKBitmap picture)
    {
        using SKData data = picture.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
