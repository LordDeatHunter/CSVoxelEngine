using System;
using System.Numerics;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The Leaf Fringe Distance graphics option: how far from the eye a chunk still draws its leaf fringe fins
/// (<see cref="LeafFringe"/>). The fins are a mesh tail of their own (<see cref="ShadowCasterMesh.Compose"/>), so a
/// chunk past the distance just draws a shorter index range in the camera, mirror and shadow passes: nothing remeshes
/// when the player moves or the option changes. Past the distance a crown keeps its fancy cutout faces and loses only
/// the bushy outline. The fins were ~45% of the camera pass's indices and a third of the frame at the perf-lab
/// generated-world pose (PERF.md F36), most of them in chunks far enough that a fin covers a few pixels.
/// </summary>
public static class FringeDistance
{
    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = ["32", "64", "128", "All"];

    // The reach of each level in blocks, from the eye to the nearest point of a chunk's box
    private static readonly float[] Reach = [32f, 64f, 128f, float.PositiveInfinity];

    /// <summary>How far a chunk draws the turf lying on its tops (<see cref="GrassSpread"/>) when its fins reach
    /// <paramref name="fringeReach"/>: never farther than they do, nor than anyone can see it.</summary>
    public static float SpreadReach(float fringeReach) => MathF.Min(fringeReach, SurfaceShadingConfig.GrassSpreadReachBlocks);

    /// <summary>The level that draws every fin, as before the option.</summary>
    public const int All = 3;

    /// <summary>The reach of <paramref name="level"/> in blocks (clamped to the levels).</summary>
    public static float BlocksOf(int level) => Reach[Math.Clamp(level, 0, Reach.Length - 1)];

    /// <summary>Whether the chunk whose box starts at <paramref name="chunkMin"/> draws its fins (or its spreading turf, by
    /// <see cref="SpreadReach"/>) for an eye at
    /// <paramref name="eye"/>: the nearest point of its 16-block box lies within <paramref name="reach"/>.</summary>
    public static bool ShowsFins(Vector3 chunkMin, Vector3 eye, float reach)
    {
        if (float.IsPositiveInfinity(reach)) return true;
        var nearest = Vector3.Clamp(eye, chunkMin, chunkMin + new Vector3(Chunk.Size));
        return Vector3.DistanceSquared(nearest, eye) <= reach * reach;
    }
}
