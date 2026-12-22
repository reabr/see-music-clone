using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using SeeMusicClone.Core.Playback;

namespace SeeMusicClone.Core.Tests.Playback;

public sealed class SoundFontPlaybackTests
{
    private const int Rate = 48000;
    private const int ChunkFrames = 1600; // 33 ms, as the sound card asks for

    [Theory]
    [InlineData(0.401)]
    [InlineData(0.415)]
    [InlineData(0.432)]
    public void Note_StartsAtItsOwnPositionInsideTheChunk(double noteTime)
    {
        double now = 0;
        var provider = new SoundFontSampleProvider(TestSoundFont.Create(), () => now);
        var sound = new List<float>();
        bool sent = false;

        for (int chunk = 0; chunk < 25; chunk++)
        {
            double chunkTime = chunk * ChunkFrames / (double)Rate;
            if (!sent && noteTime <= chunkTime)
            {
                now = noteTime;
                provider.Send(0, 0x90, 60, 100);
                sent = true;
            }

            now = chunkTime;
            var buffer = new float[ChunkFrames * 2];
            provider.Read(buffer, 0, buffer.Length);
            sound.AddRange(buffer);
        }

        int onset = sound.FindIndex(s => Math.Abs(s) > 0.001f) / 2;
        Assert.InRange(onset / (double)Rate - noteTime,
            SoundFontSampleProvider.SchedulingDelaySeconds - 0.001,
            SoundFontSampleProvider.SchedulingDelaySeconds + 0.005);
    }

    [Fact]
    public void LoudChords_AreLimitedInsteadOfClipping()
    {
        double now = 0;
        var provider = new SoundFontSampleProvider(TestSoundFont.Create(), () => now);
        for (int key = 40; key < 70; key++)
            provider.Send(0, 0x90, key, 127);

        float peak = 0;
        for (int chunk = 0; chunk < 30; chunk++)
        {
            now = chunk * ChunkFrames / (double)Rate;
            var buffer = new float[ChunkFrames * 2];
            provider.Read(buffer, 0, buffer.Length);
            peak = Math.Max(peak, buffer.Max(Math.Abs));
        }

        Assert.InRange(peak, 0.9f, 0.951f);
    }

    [Fact]
    public void MidiEvents_BecomeRawMessages()
    {
        var pedal = new ControlChangeEvent((SevenBitNumber)64, (SevenBitNumber)127) { Channel = (FourBitNumber)2 };
        Assert.True(SoundFontOutputDevice.TryGetMessage(pedal, out var message));
        Assert.Equal((2, 0xB0, 64, 127), message);

        Assert.True(SoundFontOutputDevice.TryGetMessage(new PitchBendEvent(8192), out message));
        Assert.Equal((0, 0xE0, 0, 64), message);

        Assert.False(SoundFontOutputDevice.TryGetMessage(new SetTempoEvent(500000), out _));
    }
}
