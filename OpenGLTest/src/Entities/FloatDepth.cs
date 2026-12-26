using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities;

/// <summary>
/// How deep a floating walker sits, GL-free and state-free: a body that floats rests with
/// <see cref="MobConfig.MobFloatDepthShare"/> of its height under the surface, its legs and belly in the water and its
/// back and head out, and in water shallower than that it stands on the bottom and wades. The walking mobs
/// (<see cref="RiggedMob"/>), the slimes and the crawlers off a wall share it, on the authoritative side; a client's
/// mirror takes the height it is sent. Main thread (it reads the live chunk map).
/// </summary>
internal static class FloatDepth
{
    // A body resting on a block may lie a float step under its top: its feet are still in the cell over it
    private const float FeetTolerance = 0.02f;

    /// <summary>The cell the feet of a body are in.</summary>
    internal static (int X, int Y, int Z) FeetCell(Vector3 feet) => (feet with { Y = feet.Y + FeetTolerance }).BlockCell();

    /// <summary>How far under the surface the feet of a floating body <paramref name="height"/> tall rest, in blocks.</summary>
    internal static float Of(float height) => height * MobConfig.MobFloatDepthShare;

    /// <summary>
    /// World Y of the fluid surface over <paramref name="feet"/>, followed up the column no farther than
    /// <paramref name="reach"/> blocks (a body deeper than that rises all the same);
    /// <see cref="float.NegativeInfinity"/> when the feet's cell holds no fluid.
    /// </summary>
    internal static float SurfaceOver(ChunkManager chunks, Vector3 feet, float reach)
    {
        var (x, y, z) = FeetCell(feet);
        var surface = chunks.GetFluidSurfaceGlobal(x, y, z);
        // A cell with fluid over it is full to its top, and the one above it holds the surface or is full in turn
        while (surface >= y + 1f && surface - feet.Y <= reach)
        {
            y++;
            var next = chunks.GetFluidSurfaceGlobal(x, y, z);
            if (float.IsNegativeInfinity(next)) break;
            surface = next;
        }
        return surface;
    }
}
