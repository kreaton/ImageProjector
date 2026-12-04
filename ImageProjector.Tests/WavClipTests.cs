using ImageProjector.Core;

namespace ImageProjector.Tests;

public class WavClipTests
{
    private static WavClip Clip(params short[] samples) => new(1, 8000, samples);

    [Fact]
    public void RoundTrips_16BitPcm()
    {
        var wav = new WavClip(2, 44100, [100, -100, 2000, -2000]).ToWav();
        var read = WavClip.Read(wav);
        Assert.NotNull(read);
        Assert.Equal(2, read.Channels);
        Assert.Equal(44100, read.SampleRate);
        Assert.Equal([100, -100, 2000, -2000], read.Samples);
    }

    [Fact]
    public void Trims_LeadingSilence_KeepingAFewMilliseconds()
    {
        var samples = new short[8000 + 4];
        samples[8000] = 20000; // the first sound, one second in
        var trimmed = Clip(samples).TrimLeadingSilence(keepSeconds: 0.001);
        Assert.Equal(8 + 4, trimmed.Samples.Length); // 1 ms at 8 kHz before it
        Assert.Equal(20000, trimmed.Samples[8]);
    }

    [Fact]
    public void Trim_KeepsStereoFramesWhole()
    {
        var samples = new short[2000];
        samples[1001] = 20000; // right channel of frame 500
        var trimmed = new WavClip(2, 8000, samples).TrimLeadingSilence(keepSeconds: 0);
        Assert.Equal(0, trimmed.Samples.Length % 2);
        Assert.Equal(20000, trimmed.Samples[1]);
    }

    [Fact]
    public void Trim_LeavesSilenceAlone() =>
        Assert.Equal(4, Clip(0, 1, -1, 0).TrimLeadingSilence().Samples.Length);

    [Fact]
    public void Volume_ScalesSamples() =>
        Assert.Equal([1000, -500], WavClip.Read(Clip(2000, -1000).ToWav(0.5))!.Samples);

    [Fact]
    public void Reads_8BitAndFloat()
    {
        var eight = Clip(0).ToWav();
        // Turn it into 8-bit by hand: one byte per sample, 128 is silence.
        byte[] wav8 = [.. eight[..44], 255, 0];
        wav8[34] = 8; wav8[32] = 1; wav8[40] = 2; wav8[28] = 0x40; wav8[29] = 0x1F;
        Assert.Equal([127 << 8, -128 << 8], WavClip.Read(wav8)!.Samples);

        byte[] wavF = [.. eight[..44], .. BitConverter.GetBytes(0.5f)];
        wavF[20] = 3; wavF[34] = 32; wavF[40] = 4;
        Assert.Equal(short.MaxValue / 2 + 1, WavClip.Read(wavF)!.Samples[0]);
    }

    [Fact]
    public void Rejects_NonWav() =>
        Assert.Null(WavClip.Read("ID3 not a wav at all"u8));
}
