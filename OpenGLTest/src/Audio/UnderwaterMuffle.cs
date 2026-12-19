using System;

namespace VoxelEngine.Audio;

/// <summary>
/// How the world sounds while the listener's head is under water, GL-free and device-free: every sound but the
/// interface's loses its highs and a little level. One amount, 0 in the air to 1 under water, eased by
/// <see cref="Step"/> so surfacing and diving never switch the tone at once; the centered mix applies it as a
/// low-pass it crossfades to (<see cref="SfxMixer"/>, <see cref="LowPassAlpha"/>), the 3D voices as OpenAL's
/// low-pass filter (<see cref="SpatialVoices"/>, <see cref="Gain"/> and <see cref="GainHf"/>).
/// </summary>
public static class UnderwaterMuffle
{
    /// <summary>The amount one step later: eased toward 1 while <paramref name="headUnderWater"/>, toward 0 in the
    /// air, at <see cref="AudioConfig.UnderwaterEaseRate"/>.</summary>
    public static float Step(float amount, bool headUnderWater, float deltaTime) =>
        MathUtils.Clamp01(MathUtils.Damp(amount, headUnderWater ? 1f : 0f, AudioConfig.UnderwaterEaseRate, deltaTime));

    /// <summary>The level of a muffled sound against the same sound in the air, 1 down to
    /// <see cref="AudioConfig.UnderwaterGain"/>.</summary>
    public static float Gain(float amount) =>
        MathUtils.Lerp(1f, AudioConfig.UnderwaterGain, MathUtils.Clamp01(amount));

    /// <summary>The level of its highs against the rest of it, 1 down to
    /// <see cref="AudioConfig.UnderwaterHighGain"/>.</summary>
    public static float GainHf(float amount) =>
        MathUtils.Lerp(1f, AudioConfig.UnderwaterHighGain, MathUtils.Clamp01(amount));

    /// <summary>The one-pole coefficient of the under-water low-pass (<see cref="AudioConfig.UnderwaterCutoffHz"/>)
    /// at <paramref name="sampleRate"/>.</summary>
    public static float LowPassAlpha(int sampleRate) =>
        MathF.Min(0.999f, 1f - MathF.Exp(-2f * MathF.PI * AudioConfig.UnderwaterCutoffHz / sampleRate));
}
