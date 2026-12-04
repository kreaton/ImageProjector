using System.Buffers.Binary;

namespace ImageProjector.Core;

/// <summary>
/// A WAV sound held in memory as 16-bit samples, so it can be started the moment it's needed.
/// Reads PCM of 8, 16, 24 or 32 bits and 32-bit float, plain or in the extensible format.
/// </summary>
public sealed class WavClip
{
    public int Channels { get; }
    public int SampleRate { get; }

    /// <summary>Interleaved samples, one per channel per frame.</summary>
    public short[] Samples { get; }

    public TimeSpan Duration => TimeSpan.FromSeconds(Samples.Length / (double)Channels / SampleRate);

    public WavClip(int channels, int sampleRate, short[] samples)
    {
        Channels = channels;
        SampleRate = sampleRate;
        Samples = samples;
    }

    /// <summary>Reads a WAV file's bytes, or returns null if it isn't a WAV this can read.</summary>
    public static WavClip? Read(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav[8..12].SequenceEqual("WAVE"u8))
            return null;

        int format = 0, channels = 0, rate = 0, bits = 0;
        ReadOnlySpan<byte> data = default;
        bool haveData = false;
        int at = 12;
        while (at + 8 <= wav.Length)
        {
            var id = wav.Slice(at, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(at + 4, 4));
            int body = at + 8;
            if (size < 0) return null;
            int available = Math.Min(size, wav.Length - body); // a cut-off file still plays what it has

            if (id.SequenceEqual("fmt "u8) && available >= 16)
            {
                var fmt = wav.Slice(body, available);
                format = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt[2..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(fmt[4..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..]);
                if (format == 0xFFFE && available >= 26)
                    format = BinaryPrimitives.ReadUInt16LittleEndian(fmt[24..]); // the sub-format's first two bytes
            }
            else if (id.SequenceEqual("data"u8))
            {
                data = wav.Slice(body, available);
                haveData = true;
            }
            at = body + size + (size & 1); // chunks are padded to an even length
        }

        if (!haveData || channels is < 1 or > 8 || rate is < 1000 or > 384000)
            return null;

        int bytesPer = bits / 8;
        bool pcm = format == 1 && bits is 8 or 16 or 24 or 32;
        bool flt = format == 3 && bits == 32;
        if (!pcm && !flt) return null;

        int count = data.Length / bytesPer / channels * channels;
        var samples = new short[count];
        for (int i = 0; i < count; i++)
        {
            var s = data.Slice(i * bytesPer, bytesPer);
            samples[i] = flt
                ? ToShort(BinaryPrimitives.ReadSingleLittleEndian(s))
                : bits switch
                {
                    8 => (short)((s[0] - 128) << 8),
                    16 => BinaryPrimitives.ReadInt16LittleEndian(s),
                    24 => (short)((s[2] << 8) | s[1]),
                    _ => (short)(BinaryPrimitives.ReadInt32LittleEndian(s) >> 16),
                };
        }
        return new WavClip(channels, rate, samples);
    }

    private static short ToShort(float value) =>
        (short)Math.Clamp(Math.Round(value * short.MaxValue), short.MinValue, short.MaxValue);

    /// <summary>
    /// The clip from just before its first sound, so a recording that begins with a pause
    /// doesn't play late. A few milliseconds are kept so the start isn't clipped.
    /// </summary>
    public WavClip TrimLeadingSilence(double threshold = 0.02, double keepSeconds = 0.004)
    {
        int limit = (int)(threshold * short.MaxValue);
        int first = Array.FindIndex(Samples, s => Math.Abs((int)s) > limit);
        if (first < 0) return this; // all quiet: leave it be
        int frame = first / Channels;
        int start = Math.Max(0, frame - (int)(keepSeconds * SampleRate)) * Channels;
        return start == 0 ? this : new WavClip(Channels, SampleRate, Samples[start..]);
    }

    /// <summary>The clip as a 16-bit PCM WAV file, at a volume from 0 to 1.</summary>
    public byte[] ToWav(double volume = 1)
    {
        volume = Math.Clamp(volume, 0, 1);
        var bytes = new byte[44 + Samples.Length * 2];
        var span = bytes.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + Samples.Length * 2);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], (short)Channels);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * Channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], (short)(Channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], Samples.Length * 2);
        for (int i = 0; i < Samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(span[(44 + i * 2)..], (short)Math.Round(Samples[i] * volume));
        return bytes;
    }
}
