using System.Numerics;

namespace VoxelEngine.DevStudio.Machines;

/// <summary>One bed of glowing embers in a lit multiblock, in the block's own volume: its middle, its extent across the
/// opening and into it, the structure's yaw and how bright it glows (0..1).</summary>
public readonly record struct EmberBed(Vector3 Center, Vector2 Size, float Yaw, float Alpha);
