using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Charging;

/// <summary>
/// What a charging staff shows, as plain data every side draws from (<see cref="ChargeOrbs"/>): how many small orbs
/// circle its tip, their two colors (the heart's and the ring's) and how far the charge has come.
/// </summary>
/// <param name="Orbs">How many orbs circle the tip; 0 for no charge.</param>
/// <param name="ColorSrgb">The heart's sRGB color: every other orb's.</param>
/// <param name="AccentSrgb">The ring's sRGB color: the orbs between.</param>
/// <param name="Level">How much of a full charge it has, 0..1.</param>
public readonly record struct ChargeLook(byte Orbs, Vector3 ColorSrgb, Vector3 AccentSrgb, float Level)
{
    /// <summary>Whether a charge is held at all.</summary>
    public bool IsHeld => Orbs > 0;

    /// <summary>The look of charging <paramref name="reading"/>: an orb for its heart and one for every active orb
    /// of its ring, at least two, in the heart's color and the first ring orb's.</summary>
    internal static ChargeLook Of(SpellReading reading)
    {
        var heart = SpellLook.ColorOf(reading);
        var accent = reading.Active.Count > 0 ? reading.Active[0].Aspect.ColorSrgb : Vector3.Lerp(heart, Vector3.One, 0.5f);
        var orbs = Math.Clamp(1 + reading.Active.Count, 2, SpellChargeConfig.MaxOrbs);
        return new ChargeLook((byte)orbs, heart, accent, 0f);
    }
}
