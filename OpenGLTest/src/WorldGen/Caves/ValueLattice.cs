using System;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// Smooth 3D value noise over a hashed lattice: a pure function of the point, the salt and the world seed, with no
/// noise object to reseed. Cheap enough to sample per cell, and coarse by design: the warp of a carved cavern's shell
/// (spider dens, outposts, jungle groves) and the patchy regions the cave dressing clusters in.
/// </summary>
internal static class ValueLattice
{
    /// <summary>The value in 0..1 at (x, y, z) of the lattice whose points lie <paramref name="spacing"/> blocks apart.</summary>
    public static float Sample(float x, float y, float z, float spacing, int salt)
    {
        float gx = x / spacing, gy = y / spacing, gz = z / spacing;
        int ix = (int)MathF.Floor(gx), iy = (int)MathF.Floor(gy), iz = (int)MathF.Floor(gz);
        var fx = Smooth(gx - ix);
        var fy = Smooth(gy - iy);
        var fz = Smooth(gz - iz);
        float Corner(int ox, int oy, int oz) => SplitMix64.Unit(
            SplitMix64.Hash(ix + ox, iz + oz, WorldGenerationConfig.Seed ^ salt ^ ((iy + oy) * 0x632BE5AB)), 0);
        var x00 = MathUtils.Lerp(Corner(0, 0, 0), Corner(1, 0, 0), fx);
        var x10 = MathUtils.Lerp(Corner(0, 1, 0), Corner(1, 1, 0), fx);
        var x01 = MathUtils.Lerp(Corner(0, 0, 1), Corner(1, 0, 1), fx);
        var x11 = MathUtils.Lerp(Corner(0, 1, 1), Corner(1, 1, 1), fx);
        return MathUtils.Lerp(MathUtils.Lerp(x00, x10, fy), MathUtils.Lerp(x01, x11, fy), fz);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
