using Acrol.App.Making;
using Acrol.Authoring;
using Xunit;

namespace Acrol.App.Tests;

/// <summary>Listening in the app plays a sound as loud as the built station will have it, and follows its volume while it plays.</summary>
public sealed class ListeningTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "acrol-listening-tests-" + Guid.NewGuid().ToString("N"));
    public ListeningTests() => Directory.CreateDirectory(_root);
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    /// <summary>A WAV file as ffmpeg decodes to: 16 bits, with a tone of the given height at the given peak in every channel.</summary>
    private string Wav(string name, double peakDb, double seconds, int channels = 2, int rate = 48000, double frequency = 997)
    {
        string file = Path.Combine(_root, name);
        int frames = (int)(seconds * rate);
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write("RIFF"u8); writer.Write(36 + frames * 2 * channels); writer.Write("WAVE"u8);
        writer.Write("fmt "u8); writer.Write(16); writer.Write((short)1); writer.Write((short)channels); writer.Write(rate); writer.Write(rate * 2 * channels); writer.Write((short)(2 * channels)); writer.Write((short)16);
        writer.Write("LIST"u8); writer.Write(4); writer.Write("INFO"u8);       // ffmpeg puts its name here; the sound comes after it
        writer.Write("data"u8); writer.Write(frames * 2 * channels);
        double peak = double.IsNegativeInfinity(peakDb) ? 0 : Math.Pow(10, peakDb / 20);
        for (int i = 0; i < frames; i++)
            for (int c = 0; c < channels; c++) writer.Write((short)Math.Round(peak * Math.Sin(2 * Math.PI * frequency * i / rate) * 32767));
        return file;
    }

    [Fact]
    public void A_part_plays_between_its_ends_with_even_fades()
    {
        var cut = new Listening.Cut(2, 10, 2, 4);
        Assert.Equal([0, 0, 0.5, 1, 1, 0.5, 0.25, 0, 0], ((double[])[0, 1.99, 3, 4, 6, 8, 9, 10, 11]).Select(cut.Level));
        Assert.Equal([1.0, 1, 0], ((double[])[2, 9.99, 10]).Select(new Listening.Cut(2, 10, 0, 0).Level));

        // Applied to samples: half a second into a fade-in of one, at half the level.
        byte[] samples = new byte[4 * 480];
        for (int i = 0; i < samples.Length / 2; i++) BitConverter.TryWriteBytes(samples.AsSpan(2 * i), (short)10000);
        Listening.Apply(samples, 1, 1, new Listening.Cut(0, 5, 1, 0), at: 0.5);
        Assert.Equal(5000, BitConverter.ToInt16(samples, 0), 5.0);
        Assert.Equal(5100, BitConverter.ToInt16(samples, samples.Length - 2), 5.0);
        Listening.Apply(samples, 1, 1, new Listening.Cut(0, 5, 0, 0), at: 5);
        Assert.Equal(0, BitConverter.ToInt16(samples, 0));
    }

    [Fact]
    public void Silence_at_the_ends_of_a_sound_is_found_as_the_build_finds_it()
    {
        string wav = Wav("tone.wav", -12, 10);
        using FileStream file = File.OpenRead(wav);
        Listening.Wav found = Listening.Open(file)!.Value;
        float[] peaks = Listening.Peaks(file, found);
        Assert.Equal(10 * Listening.PeaksPerSecond, peaks.Length);
        Assert.All(peaks, p => Assert.Equal(0.25, p, 0.01));

        // Two seconds of nothing, six of sound, two of a hiss far below it.
        float[] padded = [.. Enumerable.Range(0, 1000).Select(i => i < 200 ? 0 : i < 800 ? 0.3f : 0.0005f)];
        Assert.Equal((1.95, 8.25), Listening.WithoutSilence(padded, 10, -14));
        // The same hiss under a quiet sound is part of it.
        Assert.Equal((1.95, 10), Listening.WithoutSilence(padded, 10, -40));
        // Nothing is cut to less than three seconds, and nothing at all when the sound could not be measured.
        float[] blip = [.. Enumerable.Range(0, 1000).Select(i => i is >= 400 and < 450 ? 0.3f : 0)];
        Assert.Equal((3.95, 6.95), Listening.WithoutSilence(blip, 10, -20));
        Assert.Equal((0, 10), Listening.WithoutSilence(blip, 10, null));
        Assert.Equal((0, 10), Listening.WithoutSilence(new float[1000], 10, -20));
    }

    [Theory]
    [InlineData("83.5", 83.5)]
    [InlineData("1:23.5", 83.5)]
    [InlineData(" 1:23,45 ", 83.45)]
    [InlineData("0:07", 7.0)]
    [InlineData("12", 12.0)]
    [InlineData("1:60", null)]
    [InlineData("1:-2", null)]
    [InlineData("a", null)]
    [InlineData("", null)]
    [InlineData("1:2:3", null)]
    [InlineData("1e3", null)]
    public void A_typed_time_is_seconds_or_minutes_and_seconds(string text, double? seconds) => Assert.Equal(seconds, ViewModels.SoundRow.Seconds(text));

    [Fact]
    public void A_time_shows_minutes_seconds_and_hundredths() =>
        Assert.Equal(["0:00.00", "0:07.50", "1:23.45", "12:00.00", "0:00.00"], ((double[])[0, 7.5, 83.449999, 720, -1]).Select(ViewModels.SoundRow.Clock));

    private static double? Loudness(string wav)
    {
        using FileStream file = File.OpenRead(wav);
        return Listening.Open(file) is { } found ? Listening.Loudness(file, found) : null;
    }

    /// <summary>The standard's own check: a tone of 997 Hz at full scale in both channels is 0 LUFS, so one at -20 dB is -20 LUFS.</summary>
    [Theory]
    [InlineData(-20, -20.0)]
    [InlineData(-6, -6.0)]
    [InlineData(-40, -40.0)]
    public void Loudness_is_measured_as_the_standard_says(double peakDb, double lufs) => Assert.Equal(lufs, Loudness(Wav("tone.wav", peakDb, 3))!.Value, 0.1);

    [Fact]
    public void One_channel_counts_as_the_same_sound_from_both_sides() => Assert.Equal(-20.0, Loudness(Wav("mono.wav", -20, 3, channels: 1))!.Value, 0.1);

    [Fact]
    public void Silence_at_the_ends_does_not_count()
    {
        // Two seconds of tone and eight of silence are as loud as the tone: the build would not turn it up for the silence either.
        string file = Wav("gap.wav", -20, 2);
        using (FileStream stream = File.Open(file, FileMode.Open))
        {
            stream.Position = stream.Length;
            stream.Write(new byte[8 * 48000 * 4]);
            stream.Position = 4; stream.Write(BitConverter.GetBytes((int)stream.Length - 8));
            stream.Position = 52; stream.Write(BitConverter.GetBytes((int)stream.Length - 56));
        }
        Assert.Equal(-20.0, Loudness(file)!.Value, 0.5);       // the blocks that are half tone, half silence count a little
    }

    [Fact]
    public void What_cannot_be_measured_is_left_as_it_is()
    {
        Assert.Null(Loudness(Wav("silent.wav", double.NegativeInfinity, 2)));
        Assert.Null(Loudness(Wav("short.wav", -20, 0.2)));
        Assert.Null(Loudness(Wav("other-rate.wav", -20, 2, rate: 44100)));
        File.WriteAllText(Path.Combine(_root, "no.wav"), "not a sound");
        Assert.Null(Loudness(Path.Combine(_root, "no.wav")));
        Assert.Equal(3, Listening.GainDb(null, 3));
    }

    [Fact]
    public void A_sound_is_brought_to_the_loudness_of_the_station_and_then_to_its_own_volume()
    {
        Assert.Equal(PackBuilder.TargetLufs, Listening.TargetLufs);
        Assert.Equal(4, Listening.GainDb(-20, 0), 6);           // -20 LUFS becomes -16
        Assert.Equal(-2, Listening.GainDb(-20, -6), 6);
        Assert.Equal(-8, Listening.GainDb(-8, 0), 6);
        Assert.Equal(36, Listening.GainDb(-70, 12), 6);         // a near-silent file is not turned into noise
    }

    [Fact]
    public void Turning_up_and_down_changes_every_sample_evenly()
    {
        byte[] samples = new byte[8];
        void Fill(short value) { for (int i = 0; i < 4; i++) BitConverter.TryWriteBytes(samples.AsSpan(2 * i), value); }
        short[] Read() => [.. Enumerable.Range(0, 4).Select(i => BitConverter.ToInt16(samples, 2 * i))];

        Fill(1000);
        Listening.Apply(samples, 2, 2);
        Assert.All(Read(), s => Assert.InRange(s, 1999, 2001));
        Fill(-1000);
        Listening.Apply(samples, Listening.Factor(-6), Listening.Factor(-6));
        Assert.All(Read(), s => Assert.InRange(s, -502, -500));

        // From one volume to another without a jump: each sample a little further than the one before.
        Fill(1000);
        Listening.Apply(samples, 1, 2);
        Assert.Equal([1000, 1250, 1500, 1750], Read().Select(s => (int)s));
    }

    [Fact]
    public void What_would_be_too_loud_is_bent_not_cut_off()
    {
        byte[] samples = new byte[2 * 5];
        short[] levels = [10000, 20000, 25000, 30000, -30000];
        for (int i = 0; i < levels.Length; i++) BitConverter.TryWriteBytes(samples.AsSpan(2 * i), levels[i]);
        Listening.Apply(samples, 4, 4);         // 12 dB up: all of them far past full scale
        short[] result = [.. Enumerable.Range(0, levels.Length).Select(i => BitConverter.ToInt16(samples, 2 * i))];
        Assert.All(result, s => Assert.InRange(Math.Abs((int)s), 22900, 29200));        // above the knee, below -1 dB
        Assert.True(result[0] < result[1] && result[1] <= result[2] && result[2] <= result[3]);       // louder stays louder
        Assert.Equal(-result[3], result[4]);
    }

    /// <summary>Plays silence through Windows itself, to know that the player starts, ends and stops. On a computer without sound it only stops.</summary>
    [Fact]
    public void Windows_plays_a_sound_and_follows_its_volume()
    {
        if (!OperatingSystem.IsWindows()) return;
        using (WavePlayer? player = WavePlayer.Start(Wav("quiet.wav", double.NegativeInfinity, 0.3), 0))
        {
            Assert.NotNull(player);
            player.GainDb = -12;
            for (int i = 0; i < 300 && !player.IsDone; i++) Thread.Sleep(10);
            Assert.True(player.IsDone);     // it played to its end
        }
        string longer = Wav("long.wav", double.NegativeInfinity, 30);
        using (WavePlayer? player = WavePlayer.Start(longer, 6))
        {
            Assert.NotNull(player);
            Thread.Sleep(100);
            player.Dispose();
            Assert.True(player.IsDone);     // stopped at once
        }
        File.Delete(longer);                // and the file is free again

        File.WriteAllText(Path.Combine(_root, "no.wav"), "not a sound");
        Assert.Null(WavePlayer.Start(Path.Combine(_root, "no.wav"), 0));
        Assert.Null(WavePlayer.Start(Path.Combine(_root, "missing.wav"), 0));
    }
}
