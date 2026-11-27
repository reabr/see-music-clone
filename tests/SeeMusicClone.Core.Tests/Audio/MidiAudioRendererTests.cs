using SeeMusicClone.Core.Audio;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class MidiAudioRendererTests
{
    [Fact]
    public void ComputeNormalizingGain_ScalesPeakToTarget()
    {
        var left = new[] { 0.1f, -0.5f, 0.2f };
        var right = new[] { 0.05f, 0.25f, -0.1f };

        var gain = MidiAudioRenderer.ComputeNormalizingGain(left, right);

        Assert.Equal(0.89f / 0.5f, gain, precision: 4);
    }

    [Fact]
    public void ComputeNormalizingGain_ForSilence_IsUnity()
    {
        var silence = new float[16];

        Assert.Equal(1f, MidiAudioRenderer.ComputeNormalizingGain(silence, silence));
    }

    [Fact]
    public void RenderToWav_WithMissingSoundFont_Throws()
    {
        var renderer = new MidiAudioRenderer();

        Assert.Throws<FileNotFoundException>(() =>
            renderer.RenderToWav("song.mid", @"Z:\does-not-exist\piano.sf2", "out.wav"));
    }
}
