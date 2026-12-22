using Acrol.Authoring;

namespace Acrol.App.Making;

/// <summary>
/// What listening in the app needs so that it sounds as the station will in the game: how loud a sound is, and how to turn it up or down
/// while it plays. Works on the plain WAV that ffmpeg decodes to: 16 bits, stereo, 48 kHz.
/// </summary>
public static class Listening
{
    /// <summary>The loudness the build brings every sound to, before its own volume. The same number as in acrol-core's PackBuilder.</summary>
    public const double TargetLufs = PackBuilder.TargetLufs;

    /// <summary>How finely a sound is looked at to draw it and to find its silence: a hundredth of a second.</summary>
    public const int PeaksPerSecond = 100;

    /// <summary>The part of a sound that plays, and how it fades in and out, in seconds from the start of its file.</summary>
    public readonly record struct Cut(double Start, double End, double FadeIn, double FadeOut)
    {
        /// <summary>How much of the sound is let through at a moment: nothing outside the part, all of it between the fades, evenly more or less in them.</summary>
        public double Level(double at)
        {
            if (at < Start || at >= End) return 0;
            double level = 1;
            if (FadeIn > 0) level = Math.Min(level, (at - Start) / FadeIn);
            if (FadeOut > 0) level = Math.Min(level, (End - at) / FadeOut);
            return level;
        }
    }

    /// <summary>The highest level of each hundredth of a second, from 0 to 1.</summary>
    public static float[] Peaks(Stream file, Wav wav)
    {
        int block = 2 * wav.Channels, per = Math.Max(1, wav.Rate / PeaksPerSecond);
        long frames = wav.Length / block;
        var peaks = new float[(frames + per - 1) / per];
        byte[] buffer = new byte[per * block * 64];
        file.Position = wav.Start;
        for (long frame = 0; frame < frames;)
        {
            int count = (int)Math.Min(buffer.Length / block, frames - frame);
            file.ReadExactly(buffer, 0, count * block);
            for (int i = 0; i < count * wav.Channels; i++)
            {
                float level = Math.Abs(BitConverter.ToInt16(buffer, 2 * i) / 32768f);
                long at = (frame + i / wav.Channels) / per;
                if (level > peaks[at]) peaks[at] = level;
            }
            frame += count;
        }
        return peaks;
    }

    /// <summary>
    /// Where the build will let a sound start and end when nobody chose: without the silence at its ends, found by the build's own rule
    /// on what <see cref="Peaks"/> saw. The build measures with ffmpeg, so it may differ by a few hundredths of a second.
    /// </summary>
    public static (double Start, double End) WithoutSilence(IReadOnlyList<float> peaks, double length, double? loudness)
    {
        if (loudness is not { } loud) return (0, length);
        double silence = Math.Pow(10, (loud - PackBuilder.SilenceBelowLoudness) / 20);
        int first = -1, last = -1;
        for (int i = 0; i < peaks.Count; i++)
            if (peaks[i] >= silence) (first, last) = (first < 0 ? i : first, i);
        if (first < 0) return (0, length);
        SoundPart kept = PackBuilder.Trim(new SoundPart((double)first / PeaksPerSecond, Math.Min(length, (last + 1.0) / PeaksPerSecond), length));
        return (kept.Start, kept.End);
    }

    /// <summary>The build keeps peaks below -1 dB. Here a soft limit does, so that turning a sound up does not crackle.</summary>
    private const double Ceiling = 0.891, Knee = 0.7;

    /// <summary>More than this is never added: a near-silent file would become noise.</summary>
    private const double MostGainDb = 36;

    /// <summary>Where the sound of a WAV file is.</summary>
    public readonly record struct Wav(long Start, long Length, int Rate, int Channels);

    /// <summary>Finds the sound in a WAV file. Null when it is not 16-bit PCM.</summary>
    public static Wav? Open(Stream file)
    {
        var reader = new BinaryReader(file);
        file.Position = 0;
        if (file.Length < 12 || new string(reader.ReadChars(4)) != "RIFF") return null;
        reader.ReadInt32();
        if (new string(reader.ReadChars(4)) != "WAVE") return null;
        (int rate, int channels, bool pcm) = (0, 0, false);
        while (file.Position + 8 <= file.Length)
        {
            string name = new(reader.ReadChars(4));
            long size = reader.ReadUInt32(), start = file.Position;
            if (name == "fmt " && size >= 16)
            {
                int format = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                rate = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadUInt16();
                pcm = format == 1 && reader.ReadUInt16() == 16;
            }
            else if (name == "data")
            {
                if (!pcm || channels is < 1 or > 2) return null;
                long length = Math.Min(size, file.Length - start);      // a file that was written as a stream has no true size
                return new Wav(start, length - length % (2 * channels), rate, channels);
            }
            file.Position = start + size + (size & 1);
        }
        return null;
    }

    /// <summary>
    /// How loud the whole sound is, in LUFS, as ITU-R BS.1770 defines it and as the build measures it: weighted for the ear,
    /// in blocks of 0.4 s, leaving out the silent ones. Null for a sound that is silent, too short, or not at 48 kHz.
    /// </summary>
    public static double? Loudness(Stream file, Wav wav)
    {
        if (wav.Rate != 48000) return null;
        const int hop = 4800;                           // 0.1 s; a block is four of them
        var parts = new List<double>();                 // the power of each 0.1 s, all channels together
        var filters = new Weighting[wav.Channels];
        byte[] buffer = new byte[hop * 2 * wav.Channels];
        file.Position = wav.Start;
        long left = wav.Length;
        while (left >= buffer.Length)
        {
            file.ReadExactly(buffer);
            left -= buffer.Length;
            double sum = 0;
            for (int i = 0; i < buffer.Length; i += 2)
            {
                double y = filters[i / 2 % wav.Channels].Next(BitConverter.ToInt16(buffer, i) / 32768.0);
                sum += y * y;
            }
            parts.Add(wav.Channels == 1 ? sum * 2 : sum);       // one channel plays from both sides
        }
        var blocks = new List<double>();
        for (int i = 0; i + 4 <= parts.Count; i++) blocks.Add((parts[i] + parts[i + 1] + parts[i + 2] + parts[i + 3]) / (4 * hop));
        static double Lufs(double power) => -0.691 + 10 * Math.Log10(power);
        List<double> heard = blocks.Where(b => b > 0 && Lufs(b) > -70).ToList();
        if (heard.Count == 0) return null;
        double gate = Lufs(heard.Average()) - 10;
        return Lufs(heard.Where(b => Lufs(b) > gate).Average());
    }

    /// <summary>The two filters of BS.1770 for 48 kHz: one lifts the highs as a head does, one takes away the deep bass.</summary>
    private struct Weighting
    {
        private double _a1, _a2, _b1, _b2;

        public double Next(double x)
        {
            double a = x - -1.69065929318241 * _a1 - 0.73248077421585 * _a2;
            double shelf = 1.53512485958697 * a + -2.69169618940638 * _a1 + 1.19839281085285 * _a2;
            (_a2, _a1) = (_a1, a);
            double b = shelf - -1.99004745483398 * _b1 - 0.99007225036621 * _b2;
            double high = b - 2 * _b1 + _b2;
            (_b2, _b1) = (_b1, b);
            return high;
        }
    }

    /// <summary>How much to turn a sound up or down, in decibels, so that it plays as loud as the built station will have it.</summary>
    /// <param name="loudness">What <see cref="Loudness"/> found. Null leaves the sound as it is, but for its own volume.</param>
    /// <param name="volume">The sound's own volume in the station, in decibels.</param>
    public static double GainDb(double? loudness, double volume) => Math.Min(MostGainDb, (loudness is { } l ? TargetLufs - l : 0) + volume);

    /// <summary>
    /// Turns 16-bit samples up or down, moving evenly from one gain to the next so that a change makes no click. What would be too
    /// loud is bent, not cut off.
    /// </summary>
    /// <param name="from">The gain at the first sample, as a factor.</param>
    /// <param name="to">The gain after the last one.</param>
    /// <param name="cut">The part that plays and its fades, when not all of the sound does as it is.</param>
    /// <param name="at">Where in the sound the first sample is, in seconds.</param>
    public static void Apply(Span<byte> samples, double from, double to, Cut? cut = null, double at = 0, int rate = 48000, int channels = 2)
    {
        int count = samples.Length / 2;
        for (int i = 0; i < count; i++)
        {
            double gain = from + (to - from) * i / count;
            if (cut is { } part) gain *= part.Level(at + (double)(i / channels) / rate);
            double x = BitConverter.ToInt16(samples[(2 * i)..]) / 32768.0 * gain;
            double size = Math.Abs(x);
            if (size > Knee) x = Math.Sign(x) * (Knee + (Ceiling - Knee) * Math.Tanh((size - Knee) / (Ceiling - Knee)));
            BitConverter.TryWriteBytes(samples[(2 * i)..], (short)Math.Round(x * 32767));
        }
    }

    public static double Factor(double gainDb) => Math.Pow(10, gainDb / 20);
}
