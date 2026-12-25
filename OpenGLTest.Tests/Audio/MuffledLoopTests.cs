using System.IO;
using NAudio.Wave;
using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

public sealed class MuffledLoopTests
{
    [Fact]
    public void ItLosesTheHighs()
    {
        // An alternating full-scale signal is all treble: the open filter keeps far more of it than the muffled one
        var samples = new short[44100 * 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)((i / 2) % 2 == 0 ? 20000 : -20000);
        var format = new WaveFormat(44100, 16, 2);
        Assert.True(Energy(samples, format, AudioConfig.RainOpenCutoffHz) > 10f * Energy(samples, format, AudioConfig.RainMuffledCutoffHz));
    }

    [Theory]
    [InlineData(AudioConfig.RainLoopPath)]
    [InlineData(AudioConfig.WindLoopPath)]
    public void TheShippedLoopsLoadWithSound(string shipped)
    {
        var samples = MuffledLoop.ReadWav(Path.Combine(TestContent.FindAssetsRoot(), shipped["assets/".Length..]), out var format);
        Assert.Equal(0, samples.Length % format.Channels);
        Assert.Contains(samples, s => s != 0);
    }

    private static float Energy(short[] samples, WaveFormat format, float cutoffHz)
    {
        var loop = new MuffledLoop(samples, format) { Volume = 1f, CutoffHz = cutoffHz };
        var buffer = new float[8192];
        loop.Read(buffer, 0, buffer.Length);
        var energy = 0f;
        for (var i = buffer.Length / 2; i < buffer.Length; i++) energy += buffer[i] * buffer[i];
        return energy;
    }
}
