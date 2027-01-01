using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Simulation.Museum;

namespace VoxelEngine.Particles;

/// <summary>The bit of dust a fossil part shakes off as it is set in its place on a museum pedestal, in the grain of old
/// bone. Cosmetic: every side that shows the world makes its own.</summary>
internal static class PedestalDust
{
    private static readonly ushort Bone = ContentRegistry.RequireBlock("old_bone").Id;

    /// <summary>Shakes it off the part <paramref name="part"/> of the skeleton on <paramref name="pedestal"/>.</summary>
    internal static void Shake(BlockDebrisSystem debris, Pedestal pedestal, int part)
    {
        if (pedestal.Skeleton is not { } skeleton) return;
        var at = Vector3.Transform(skeleton.MiddleOf(part), skeleton.PlacedOn(pedestal.Type, pedestal.Anchor, pedestal.Facing));
        debris.Puff(at, at.Floor(), Bone, MuseumConfig.DustChips, MuseumConfig.DustSpeed, MuseumConfig.DustSize);
    }
}
