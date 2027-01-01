using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>One plant that comes up on the fallen Antlered One.</summary>
/// <param name="BlockId">The plant block it looks like.</param>
/// <param name="Root">Where it stands on the body.</param>
/// <param name="Turn">Its yaw.</param>
/// <param name="Size">Its size grown, as a share of the block's.</param>
/// <param name="From">Seconds after the killing blow at which it breaks through.</param>
internal readonly record struct Sprig(ushort BlockId, Vector3 Root, float Turn, float Size, float From)
{
    /// <summary>Its size <paramref name="age"/> seconds in, 0 before it is there: it springs open a little past its size.</summary>
    public float SizeAt(float age) => age <= From
        ? 0f
        : Size * MathUtils.EaseOutBack(MathUtils.Clamp01((age - From) / GardenDeathConfig.SprigOpenSeconds));
}
