using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Acrol.App.Making;

namespace Acrol.App;

/// <summary>
/// Plays a WAV file through Windows, a twentieth of a second at a time, so that its volume can change while it plays.
/// Windows' own "play this file" cannot do that. Nothing is installed for it: it uses winmm.dll, which every Windows has.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WavePlayer : IDisposable
{
    private const int Frames = 2400, Slots = 3;         // 0.05 s each: a change of volume is heard within about 0.15 s
    private static readonly int HeaderSize = Marshal.SizeOf<WaveHeader>();
    private static readonly int FlagsAt = (int)Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Flags)), LengthAt = (int)Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Length));

    private readonly FileStream _file;
    private readonly Listening.Wav _wav;
    private readonly Thread _thread;
    private readonly Listening.Cut? _cut;
    private readonly double _from;
    private volatile bool _stop;
    private double _gain;

    private WavePlayer(FileStream file, Listening.Wav wav, double gainDb, Listening.Cut? cut, double from)
    {
        (_file, _wav, _gain, _cut, _from) = (file, wav, Listening.Factor(gainDb), cut, from);
        _thread = new Thread(Run) { IsBackground = true, Name = "ACROL listening" };
    }

    /// <summary>Whether the sound has played to its end, or could not be played.</summary>
    public bool IsDone => !_thread.IsAlive;

    /// <summary>How much louder or quieter than the file it plays, from now on.</summary>
    public double GainDb { set => Volatile.Write(ref _gain, Listening.Factor(value)); }

    /// <summary>Starts playing. Null when the file is not a WAV that can be played this way.</summary>
    /// <param name="cut">The part that plays and its fades. Null plays all of it as it is.</param>
    /// <param name="from">Where to start, in seconds from the start of the file.</param>
    public static WavePlayer? Start(string path, double gainDb, Listening.Cut? cut = null, double from = 0)
    {
        FileStream? file = null;
        try
        {
            // The one who asked may delete the file as soon as it stops.
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (Listening.Open(file) is not { } wav) { file.Dispose(); return null; }
            var player = new WavePlayer(file, wav, gainDb, cut, from);
            player._thread.Start();
            return player;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            file?.Dispose();
            return null;
        }
    }

    private void Run()
    {
        int block = 2 * _wav.Channels, size = Frames * block;
        var format = new WaveFormat
        {
            Tag = 1, Channels = (ushort)_wav.Channels, Rate = (uint)_wav.Rate, BitsPerSample = 16,
            BlockAlign = (ushort)(2 * _wav.Channels), BytesPerSecond = (uint)(_wav.Rate * 2 * _wav.Channels)
        };
        nint device = 0;
        nint[] headers = new nint[Slots];
        bool[] queued = new bool[Slots];
        try
        {
            using (_file)
            {
                if (waveOutOpen(out device, uint.MaxValue, in format, 0, 0, 0) != 0) return;       // no sound device: nothing to hear
                for (int i = 0; i < Slots; i++)
                {
                    headers[i] = Marshal.AllocHGlobal(HeaderSize + size);
                    Marshal.StructureToPtr(new WaveHeader { Data = headers[i] + HeaderSize, Length = (uint)size }, headers[i], false);
                }
                byte[] chunk = new byte[size];
                long all = _wav.Length / block, frame = Math.Clamp((long)Math.Round(_from * _wav.Rate), 0, all);
                long last = _cut is { } part ? Math.Clamp((long)Math.Round(part.End * _wav.Rate), frame, all) : all;
                _file.Position = _wav.Start + frame * block;
                double gain = Volatile.Read(ref _gain);
                while (!_stop)
                {
                    bool busy = false;
                    for (int i = 0; i < Slots && !_stop; i++)
                    {
                        if (queued[i])
                        {
                            if ((Marshal.ReadInt32(headers[i], FlagsAt) & 1) == 0) { busy = true; continue; }       // still playing
                            waveOutUnprepareHeader(device, headers[i], (uint)HeaderSize);
                            queued[i] = false;
                        }
                        int count = (int)Math.Min(Frames, last - frame) * block;
                        if (count <= 0) continue;
                        _file.ReadExactly(chunk, 0, count);
                        double next = Volatile.Read(ref _gain);
                        Listening.Apply(chunk.AsSpan(0, count), gain, next, _cut, (double)frame / _wav.Rate, _wav.Rate, _wav.Channels);
                        frame += count / block;
                        gain = next;
                        Marshal.Copy(chunk, 0, headers[i] + HeaderSize, count);
                        Marshal.WriteInt32(headers[i], LengthAt, count);
                        Marshal.WriteInt32(headers[i], FlagsAt, 0);
                        if (waveOutPrepareHeader(device, headers[i], (uint)HeaderSize) != 0 || waveOutWrite(device, headers[i], (uint)HeaderSize) != 0) return;
                        queued[i] = busy = true;
                    }
                    if (!busy) return;      // all of it was played
                    Thread.Sleep(5);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }      // the file went away: stop
        finally
        {
            if (device != 0)
            {
                waveOutReset(device);
                for (int i = 0; i < Slots; i++)
                    if (queued[i]) waveOutUnprepareHeader(device, headers[i], (uint)HeaderSize);
                waveOutClose(device);
            }
            foreach (nint header in headers)
                if (header != 0) Marshal.FreeHGlobal(header);
        }
    }

    /// <summary>Stops the sound at once.</summary>
    public void Dispose()
    {
        _stop = true;
        if (_thread.IsAlive && Thread.CurrentThread != _thread) _thread.Join(1000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out nint device, uint id, in WaveFormat format, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(nint device);
    [DllImport("winmm.dll")] private static extern int waveOutClose(nint device);
}
