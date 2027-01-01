using System.Numerics;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// The cast's rules, GL-free, shared by singleplayer, the server and a client's wind-up: holding right-click with a rod
/// winds it up to full over <see cref="FishingConfig.CastChargeSeconds"/>; a release under
/// <see cref="FishingConfig.CastMinCharge"/> casts nothing; otherwise the lure leaves in front of the eye, a little above
/// the aim, at the rod's cast speed scaled from <see cref="FishingConfig.CastMinPower"/> (a flick) to full by the charge
/// squared, so a longer hold throws it further, as a drawn bow does.
/// </summary>
public static class FishingCast
{
    /// <summary>The wind-up after holding <paramref name="heldSeconds"/>, 0..1.</summary>
    public static float ChargeOf(float heldSeconds) => MathUtils.Clamp01(heldSeconds / FishingConfig.CastChargeSeconds);

    /// <summary>Whether a release at <paramref name="charge"/> casts at all.</summary>
    public static bool Casts(float charge) => charge >= FishingConfig.CastMinCharge;

    /// <summary>The share of the rod's cast speed a release at <paramref name="charge"/> throws with.</summary>
    public static float PowerOf(float charge) =>
        MathUtils.Lerp(FishingConfig.CastMinPower, 1f, MathUtils.Clamp01(charge) * MathUtils.Clamp01(charge));

    /// <summary>Where the lure leaves from and how fast, cast from <paramref name="eye"/> looking along
    /// <paramref name="look"/> (a unit vector) with a rod of <paramref name="castSpeed"/> at <paramref name="charge"/>.</summary>
    public static (Vector3 Start, Vector3 Velocity) Launch(Vector3 eye, Vector3 look, float castSpeed, float charge)
    {
        var direction = Vector3.Normalize(look + new Vector3(0f, FishingConfig.CastLift, 0f));
        return (eye + look * FishingConfig.CastForwardBlocks, direction * castSpeed * PowerOf(charge));
    }
}
