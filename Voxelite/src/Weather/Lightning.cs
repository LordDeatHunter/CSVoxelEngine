using System;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Weather;

/// <summary>
/// A storm's lightning as a pure function of the lighting clock, GL-free: the clock is cut into short slots, each
/// striking with a chance of the storm's strength times <see cref="WeatherConfig.LightningPerSecond"/> per second,
/// from a hash of the slot alone, so every client of one server (whose clocks it keeps in step) flashes together with
/// no strike on the wire. A strike's flash is a fast rise, a flicker and a decay over
/// <see cref="WeatherConfig.LightningFlashSeconds"/>.
/// </summary>
public static class Lightning
{
    // Slots are a flash long, so at most one strike's flash is alive at a time
    private const double SlotSeconds = WeatherConfig.LightningFlashSeconds;

    /// <summary>The slot clock <paramref name="time"/> lies in.</summary>
    internal static long SlotAt(double time) => double.IsFinite(time) ? (long)Math.Floor(time / SlotSeconds) : 0;

    /// <summary>How far off the strike of slot <paramref name="slot"/> is, 0 overhead to 1 at the horizon.</summary>
    internal static float DistanceOf(long slot) => SplitMix64.Unit(HashOf(slot), 1);

    private static ulong HashOf(long slot) => SplitMix64.Hash((int)slot, (int)(slot >> 32), 0x7A11);

    /// <summary>Whether a strike starts in slot <paramref name="slot"/> at storm strength <paramref name="storm"/>.</summary>
    public static bool Strikes(long slot, float storm)
    {
        if (storm <= 0f) return false;
        var chance = MathUtils.Clamp01(storm * WeatherConfig.LightningPerSecond * (float)SlotSeconds);
        return SplitMix64.Unit(HashOf(slot), 0) < chance;
    }

    /// <summary>Whether a strike started within the last <paramref name="seconds"/> before clock
    /// <paramref name="time"/> under a storm of <paramref name="storm"/> (the book's lightning moment).</summary>
    public static bool StruckWithin(double time, double seconds, float storm)
    {
        if (storm <= 0f || !double.IsFinite(time)) return false;
        var last = SlotAt(time);
        for (var slot = SlotAt(time - seconds); slot <= last; slot++)
            if (Strikes(slot, storm)) return true;
        return false;
    }

    /// <summary>The flash at clock <paramref name="time"/> under a storm of <paramref name="storm"/>, 0..1: 0 between
    /// strikes, peaking right after one starts and flickering out over its slot.</summary>
    public static float Flash(double time, float storm)
    {
        if (storm <= 0f || !double.IsFinite(time)) return 0f;
        var slot = SlotAt(time);
        if (!Strikes(slot, storm)) return 0f;
        var t = (float)((time - slot * SlotSeconds) / SlotSeconds);
        // A sharp first stroke, a dimmer return stroke a moment later, then the decay
        var stroke = MathF.Exp(-t * 9f) + 0.6f * MathF.Exp(-MathF.Abs(t - 0.35f) * 30f);
        return MathUtils.Clamp01(stroke);
    }
}
