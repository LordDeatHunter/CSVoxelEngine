using System.Numerics;

namespace VoxelEngine.Effects.Water;

/// <summary>
/// What clear water sight (the goggles, <c>GearAbility.ClearWaterSight</c>) changes about the
/// underwater view: the wet fog reaches further and the deep-water darkness is mostly lifted. Pure
/// functions the frame's fog evaluates; an eye without the ability keeps its inputs exactly.
/// </summary>
public static class WaterGoggles
{
    /// <summary>The wet fog's far distance: <paramref name="far"/> stretched by <see cref="GearConfig.WaterSightFogFarFactor"/> when worn.</summary>
    public static float FogFar(float far, bool worn) => worn ? far * GearConfig.WaterSightFogFarFactor : far;

    /// <summary>The deep-water dim (<see cref="DeepWaterFog.Dim"/>): scaled down to <see cref="GearConfig.WaterSightDepthDimFactor"/> of itself when worn.</summary>
    public static Vector3 Dim(Vector3 dim, bool worn) => worn ? dim * GearConfig.WaterSightDepthDimFactor : dim;
}
