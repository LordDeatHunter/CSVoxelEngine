using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Glide;

/// <summary>
/// How a glide answers to the look, GL-free: the speeds it settles at for a pitch, how it turns and how far it banks.
/// A parachute settles at one sink whatever the look and only leans. Shared by the flying body (<see cref="GlideWing"/>)
/// and the pose of every player seen gliding.
/// </summary>
public static class GlideRules
{
    /// <summary>What a glider opening is heard as.</summary>
    public const string OpenSfx = SfxLibrary.GliderOpenGroup;

    /// <summary>What a glider folding is heard as.</summary>
    public const string FoldSfx = SfxLibrary.GliderFoldGroup;

    /// <summary>
    /// The forward speed and the sink, both in blocks a second, <paramref name="wing"/> settles at for a look at
    /// <paramref name="pitchDegrees"/>: its level pair, sped up into its dive the farther down the look is (the sink
    /// later than the speed, so a shallow dive pays), and slowed as it goes up. The sink is never below a share of the
    /// level one: nothing climbs.
    /// </summary>
    public static (float Speed, float Sink) Settled(GlideProfile wing, float pitchDegrees)
    {
        if (pitchDegrees >= 0f)
        {
            var slow = MathUtils.SmoothStep(0f, GlideConfig.SlowPitchDegrees, pitchDegrees);
            return (MathUtils.Lerp(wing.Speed, wing.Speed * GlideConfig.SlowSpeedShare, slow),
                MathUtils.Lerp(wing.Sink, wing.Sink * GlideConfig.SlowSinkShare, slow));
        }
        var dive = MathUtils.Clamp01(-pitchDegrees / GlideConfig.DivePitchDegrees);
        return (MathUtils.Lerp(wing.Speed, wing.DiveSpeed, dive), MathUtils.Lerp(wing.Sink, wing.DiveSink, dive * dive));
    }

    /// <summary>The heading (yaw, degrees) after <paramref name="deltaTime"/> of turning after a look at
    /// <paramref name="lookYaw"/>.</summary>
    public static float Turn(float heading, float lookYaw, float deltaTime) =>
        MathUtils.DampAngle(heading, lookYaw, GlideConfig.TurnRate, deltaTime);

    /// <summary>How far a glide on <paramref name="heading"/> banks into its turn after <paramref name="lookYaw"/>:
    /// -1 (hard left) to 1 (hard right).</summary>
    public static float BankOf(float heading, float lookYaw) =>
        Math.Clamp(PlayerModel.WrapDegrees(lookYaw - heading) / GlideConfig.BankFullDegrees, -1f, 1f);

    /// <summary>How far a parachute drifting at <paramref name="drift"/> (blocks a second along x and z) leans for a body
    /// facing <paramref name="bodyYaw"/>, the way <see cref="BankOf"/> counts: over to the side it drifts to.</summary>
    public static float LeanOf(GlideProfile wing, Vector2 drift, float bodyYaw)
    {
        if (wing.Speed <= 0f) return 0f;
        var yaw = MathUtils.ToRadians(bodyYaw);
        var side = drift.Y * MathF.Cos(yaw) - drift.X * MathF.Sin(yaw);
        return Math.Clamp(side / wing.Speed, -1f, 1f) * GlideConfig.ParachuteLeanShare;
    }

    /// <summary>How fast <paramref name="speed"/> is for <paramref name="wing"/>: 0 at its slowest float, 1 in its
    /// steepest dive; a parachute always floats.</summary>
    public static float SpeedShare(GlideProfile wing, float speed) => wing.Parachute ? 0f
        : MathUtils.Clamp01(MathUtils.InverseLerp(wing.Speed * GlideConfig.SlowSpeedShare, wing.DiveSpeed, speed));

    /// <summary>The yaw and pitch (degrees) of the unit <paramref name="look"/>.</summary>
    internal static (float Yaw, float Pitch) Angles(Vector3 look) =>
        (MathUtils.ToDegrees(MathF.Atan2(look.Z, look.X)), MathUtils.ToDegrees(MathF.Asin(Math.Clamp(look.Y, -1f, 1f))));
}
