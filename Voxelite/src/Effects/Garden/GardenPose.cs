using System.Numerics;

namespace VoxelEngine.Effects.Garden;

/// <summary>One piece of a gate's heart at a moment: where it is in its cell, how much warm light it gives off (0 to 1) and
/// whether it is there at all.</summary>
internal readonly record struct GardenPose(Matrix4x4 Model, float Glow = 0f, bool Visible = true)
{
    internal static readonly GardenPose Hidden = new(Matrix4x4.Identity, Visible: false);
}
