using System;
using System.Numerics;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.Simulation.Garden;

/// <summary>How a statue's figure looks at one moment, for drawing it: in the world, breaking, or in the DevStudio.</summary>
/// <param name="Floor">The middle of the floor its plinth stands on.</param>
/// <param name="BodyYaw">The way its body faces, radians.</param>
/// <param name="Pose">Its head and arms.</param>
/// <param name="Tremor">How far through its last tremor it is (0..1).</param>
/// <param name="Clock">Seconds, for the trembling.</param>
public readonly record struct StatueLook(Vector3 Floor, float BodyYaw, StatuePose Pose, float Tremor = 0f, float Clock = 0f)
{
    internal static StatueLook Of(GardenStatue statue) => new(statue.Floor, statue.BodyYaw,
        new StatuePose(statue.ShownHeadYaw, statue.ShownHeadPitch, statue.Spot.Holds ? 1f : 0f), statue.Tremor, statue.CrumbleIn ?? 0f);

    /// <summary>Whether the stone shows its cracks.</summary>
    public bool IsCracked => Tremor >= GardenStatueConfig.CrackShare;

    /// <summary>The figure's root: its soles on the plinth, shaken by the tremor.</summary>
    public Matrix4x4 Root
    {
        get
        {
            var swing = Clock * GardenStatueConfig.TremorRate * MathF.Tau;
            var shake = new Vector3(MathF.Sin(swing), 0f, MathF.Cos(swing * 0.73f)) * (GardenStatueConfig.TremorReach * Tremor);
            return Matrix4x4.CreateRotationY(BodyYaw)
                   * Matrix4x4.CreateTranslation(Floor + shake + new Vector3(0f, StatueBody.PlinthTop, 0f));
        }
    }

    /// <summary>The matrix that stands a held thing with the box (<paramref name="min"/>, <paramref name="max"/>) upright in
    /// the hands, its face the way the body faces, <paramref name="heldFor"/> seconds after it was laid there.</summary>
    internal Matrix4x4 HeldMatrix(Vector3 min, Vector3 max, float heldFor)
    {
        var size = max - min;
        var scale = GardenStatueConfig.GiftSize / MathF.Max(MathF.Max(size.X, size.Y), MathF.Max(size.Z, 1e-3f));
        var settled = MathUtils.EaseOutCubic(MathUtils.Clamp01(heldFor / GardenStatueConfig.GiftSeconds));
        var lift = size.Y * scale * 0.5f + (1f - settled) * GardenStatueConfig.GiftRise;
        return Matrix4x4.CreateTranslation(-(min + max) * 0.5f)
               * Matrix4x4.CreateScale(scale)
               * Matrix4x4.CreateTranslation(StatuePose.Hands + new Vector3(0f, lift, 0f))
               * Root;
    }
}
