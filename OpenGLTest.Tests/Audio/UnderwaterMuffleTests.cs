using System;
using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>
/// The world under water (<see cref="UnderwaterMuffle"/>, <see cref="SfxMixer"/>): the muffle eases in and out and
/// never switches, a muffled world sound loses its highs far more than its lows and some level over all, and the
/// interface's sounds are never touched.
/// </summary>
public sealed class UnderwaterMuffleTests
{
    // A tone of period samples per cycle, as interleaved stereo frames
    private static short[] Tone(int frames, int period, short peak)
    {
        var samples = new short[frames * SfxMixer.Channels];
        for (var frame = 0; frame < frames; frame++)
        {
            var value = (short)(peak * MathF.Sin(2f * MathF.PI * frame / period));
            for (var channel = 0; channel < SfxMixer.Channels; channel++)
                samples[frame * SfxMixer.Channels + channel] = value;
        }
        return samples;
    }

    // The peak of the mixer's output over a clip's last half, once the muffle and the filter have settled
    private static int SettledPeak(float muffle, short[] clip, bool isInterface = false)
    {
        using var mixer = new SfxMixer { Muffle = muffle };
        mixer.Play(clip, isInterface: isInterface);
        var buffer = new byte[clip.Length * 2];
        mixer.Read(buffer, 0, buffer.Length);
        var peak = 0;
        for (var sample = clip.Length / 2; sample < clip.Length; sample++)
            peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(buffer, sample * 2)));
        return peak;
    }

    [Fact]
    public void TheMuffleEasesInUnderWaterAndBackOutInTheAirWithoutEverJumping()
    {
        var amount = 0f;
        var previous = 0f;
        for (var step = 0; step < 600; step++)
        {
            amount = UnderwaterMuffle.Step(amount, headUnderWater: true, 1f / 60f);
            Assert.InRange(amount, previous, 1f);
            Assert.True(amount - previous < 0.5f, "the muffle switched on within a frame");
            previous = amount;
        }
        Assert.True(amount > 0.99f, "ten seconds under water never fully muffled");

        for (var step = 0; step < 600; step++)
        {
            amount = UnderwaterMuffle.Step(amount, headUnderWater: false, 1f / 60f);
            Assert.InRange(amount, 0f, previous);
            previous = amount;
        }
        Assert.True(amount < 0.01f, "ten seconds in the air never cleared the muffle");
    }

    [Fact]
    public void AMuffledSoundIsQuieterAndItsHighsQuieterStill()
    {
        Assert.Equal(1f, UnderwaterMuffle.Gain(0f));
        Assert.Equal(1f, UnderwaterMuffle.GainHf(0f));
        Assert.True(UnderwaterMuffle.Gain(1f) < 1f);
        Assert.True(UnderwaterMuffle.GainHf(1f) < UnderwaterMuffle.Gain(1f));
        Assert.True(UnderwaterMuffle.Gain(0.5f) < 1f && UnderwaterMuffle.Gain(0.5f) > UnderwaterMuffle.Gain(1f));
    }

    [Fact]
    public void TheMixerTakesTheHighsOffAWorldSoundUnderWaterAndLeavesItsLowsNearlyWhole()
    {
        const short peak = 10000;
        var frames = SfxMixer.SampleRate / 2;
        // 5.5 kHz and 110 Hz: far above and far below the under-water cutoff
        var high = Tone(frames, 8, peak);
        var low = Tone(frames, 400, peak);

        var dryHigh = SettledPeak(0f, high);
        var wetHigh = SettledPeak(1f, high);
        var dryLow = SettledPeak(0f, low);
        var wetLow = SettledPeak(1f, low);

        Assert.InRange(dryHigh, peak * 0.95f, peak);
        Assert.InRange(dryLow, peak * 0.95f, peak);
        Assert.True(wetHigh < dryHigh * 0.15f, $"the highs kept {wetHigh} of {dryHigh} under water");
        Assert.True(wetLow < dryLow, "a low sound lost no level under water");
        Assert.True(wetLow > dryLow * 0.5f, $"the lows kept only {wetLow} of {dryLow} under water");
    }

    [Fact]
    public void AnInterfaceSoundIsNeverMuffled()
    {
        var click = Tone(SfxMixer.SampleRate / 2, 8, 10000);
        Assert.Equal(SettledPeak(0f, click, isInterface: true), SettledPeak(1f, click, isInterface: true));
    }

    [Fact]
    public void GoingUnderFadesASoundDownAndNeverCutsIt()
    {
        var tone = Tone(SfxMixer.SampleRate / 2, 8, 10000);
        using var mixer = new SfxMixer();
        mixer.Play(tone);
        var buffer = new byte[tone.Length * 2];
        // The first tenth of a second in the air, then the head goes under between two reads
        var head = tone.Length / 5 * 2;
        mixer.Read(buffer, 0, head);
        mixer.Muffle = 1f;
        mixer.Read(buffer, head, buffer.Length - head);

        // The cycle right after the change is still nearly as loud as the one before it
        int PeakOfCycle(int firstSample)
        {
            var peak = 0;
            for (var sample = firstSample; sample < firstSample + 16; sample++)
                peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(buffer, sample * 2)));
            return peak;
        }
        var before = PeakOfCycle(head / 2 - 16);
        var justAfter = PeakOfCycle(head / 2);
        var settled = PeakOfCycle(tone.Length - 16);
        Assert.True(justAfter > before * 0.8f, $"the sound dropped from {before} to {justAfter} within one cycle");
        Assert.True(settled < before * 0.15f);
    }
}
