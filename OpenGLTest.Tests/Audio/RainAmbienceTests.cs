using System;
using System.IO;
using NAudio.Wave;
using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

public sealed class RainAmbienceTests
{
    private const float SurfaceY = 80f;

    [Fact]
    public void SilentWithoutRain() => Assert.Equal(0f, RainAmbience.TargetVolume(0f, 0f, SurfaceY));

    [Fact]
    public void FullRainInTheOpenIsFullVolume() => Assert.Equal(1f, RainAmbience.TargetVolume(1f, 0f, SurfaceY));

    [Fact]
    public void FadesTheDeeperTheEyeGoesAndIsGoneDeepUnderground()
    {
        var previous = RainAmbience.TargetVolume(1f, 0f, SurfaceY);
        for (var depth = 2f; depth <= AudioConfig.RainFadeDepthBlocks; depth += 2f)
        {
            var volume = RainAmbience.TargetVolume(1f, depth, SurfaceY - depth);
            Assert.True(volume < previous, $"depth {depth}: {volume} >= {previous}");
            previous = volume;
        }
        Assert.Equal(0f, RainAmbience.TargetVolume(1f, AudioConfig.RainFadeDepthBlocks * 2f, 0f));
    }

    [Fact]
    public void FadesThroughTheCloudsAndIsGoneAboveThem()
    {
        Assert.Equal(1f, RainAmbience.CloudFade(WorldGenerationConfig.CloudSlabBottomY - 1f));
        var inside = RainAmbience.CloudFade((WorldGenerationConfig.CloudSlabBottomY + WorldGenerationConfig.CloudSlabTopY) / 2f);
        Assert.InRange(inside, 0.01f, 0.99f);
        Assert.Equal(0f, RainAmbience.TargetVolume(1f, 0f, WorldGenerationConfig.CloudSlabTopY + AudioConfig.RainCloudFadeAboveBlocks));
    }

    [Fact]
    public void LessSkyLightMuffles()
    {
        var previous = float.MaxValue;
        for (var open = 1f; open >= 0f; open -= 0.25f)
        {
            var cutoff = RainAmbience.CutoffHz(open);
            Assert.True(cutoff < previous);
            previous = cutoff;
        }
        Assert.Equal(AudioConfig.RainMuffledCutoffHz, RainAmbience.CutoffHz(0f), 1);
        Assert.Equal(AudioConfig.RainOpenCutoffHz, RainAmbience.CutoffHz(1f), 1);
    }

    [Fact]
    public void MuffledLoopLosesTheHighs()
    {
        // An alternating full-scale signal is all treble: the open filter keeps far more of it than the muffled one
        var samples = new short[44100 * 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)((i / 2) % 2 == 0 ? 20000 : -20000);
        var format = new WaveFormat(44100, 16, 2);
        Assert.True(Energy(samples, format, AudioConfig.RainOpenCutoffHz) > 10f * Energy(samples, format, AudioConfig.RainMuffledCutoffHz));
    }

    [Fact]
    public void MissingLoopDisablesGracefully()
    {
        using var rain = new RainAmbience("no-such-rain.wav");
        Assert.False(rain.Enabled);
        rain.Update(1f, 1f, 0f, 0f, SurfaceY, 0.016f);
        Assert.Equal(0f, rain.Volume);
    }

    [Fact]
    public void ShippedLoopLoadsWithSound()
    {
        var path = Path.Combine(TestContent.FindAssetsRoot(), AudioConfig.RainLoopPath["assets/".Length..]);
        var samples = RainAmbience.LoadLoop(path, out var format);
        Assert.Equal(0, samples.Length % format.Channels);
        Assert.Contains(samples, s => s != 0);
    }

    private static float Energy(short[] samples, WaveFormat format, float cutoffHz)
    {
        var loop = new RainAmbience.MuffledLoop(samples, format) { Volume = 1f, CutoffHz = cutoffHz };
        var buffer = new float[8192];
        loop.Read(buffer, 0, buffer.Length);
        var energy = 0f;
        for (var i = buffer.Length / 2; i < buffer.Length; i++) energy += buffer[i] * buffer[i];
        return energy;
    }
}
