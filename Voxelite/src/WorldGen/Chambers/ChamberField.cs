using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// The chamber field: the signed distance to every gathered site's domes, shafts and passages, joined with a smooth
/// minimum (<see cref="ChamberConfig.Blend"/>), evaluated at a point moved by a low-frequency warp and roughened by finer
/// wall noise that spares the floor. The warp, the wall noise and the floor roll are <see cref="ValueLattice"/> fields
/// sampled on a world-aligned stride-<see cref="Stride"/> lattice (salts <see cref="WarpXSalt"/> on) and blended per cell
/// with <see cref="OreNoiseLattice.Trilinear"/>, so a chunk and a point query read the very same floats.
/// </summary>
internal static class ChamberField
{
    internal const int Stride = 4;
    internal const int Channels = 5;
    internal const int ChWarpX = 0, ChWarpY = 1, ChWarpZ = 2, ChDetail = 3, ChRoll = 4;

    internal const int WarpXSalt = 0x6C10;
    internal const int WarpYSalt = 0x6C11;
    internal const int WarpZSalt = 0x6C12;
    internal const int DetailSalt = 0x6C13;
    internal const int RollSalt = 0x6C14;

    /// <summary>
    /// A lattice cell whose eight corners all lie at least this far outside the field is rock throughout, and one whose
    /// corners all lie this far inside is open throughout (forms aside): every cell lies within half a lattice diagonal
    /// (2√3) of a corner, and the field, warp and wall noise included, changes by less than 1.6 per block.
    /// </summary>
    internal const float SureMargin = 2f * 1.7320508f * 1.6f;

    private const float Far = 1e9f;

    /// <summary>The five channels at lattice point (x, y, z), each in -1..1.</summary>
    internal static void SamplePoint(int x, int y, int z, Span<float> into)
    {
        into[ChWarpX] = ValueLattice.Sample(x, y, z, ChamberConfig.WarpSpacing, WarpXSalt) * 2f - 1f;
        into[ChWarpY] = ValueLattice.Sample(x, y, z, ChamberConfig.WarpSpacing, WarpYSalt) * 2f - 1f;
        into[ChWarpZ] = ValueLattice.Sample(x, y, z, ChamberConfig.WarpSpacing, WarpZSalt) * 2f - 1f;
        into[ChDetail] = ValueLattice.Sample(x, y, z, ChamberConfig.DetailSpacing, DetailSalt) * 2f - 1f;
        into[ChRoll] = ValueLattice.Sample(x, y, z, ChamberConfig.RollSpacing, RollSalt) * 2f - 1f;
    }

    /// <summary>Polynomial smooth minimum: exactly the minimum where the two lie a blend width or more apart.</summary>
    internal static float SmoothMin(float a, float b)
    {
        const float k = ChamberConfig.Blend;
        var h = MathF.Max(k - MathF.Abs(a - b), 0f) / k;
        return MathF.Min(a, b) - h * h * k * 0.25f;
    }

    /// <summary>
    /// The field at world cell (cellX, cellY, cellZ), sampled at (px, py, pz) (the cell's center, or a lattice point),
    /// given the five channel values there. Writes each site's own distance (its domes and shafts) into
    /// <paramref name="siteDistance"/> (<see cref="Far"/> where the site's box misses the cell) and says whether a passage
    /// holds the point. Negative is open.
    /// </summary>
    internal static float Evaluate(List<ChamberSite> sites, int cellX, int cellY, int cellZ, float px, float py, float pz,
        ReadOnlySpan<float> ch, Span<float> siteDistance, out bool inPassage)
    {
        var x = px + ch[ChWarpX] * ChamberConfig.WarpAcross;
        var y = py + ch[ChWarpY] * ChamberConfig.WarpUp;
        var z = pz + ch[ChWarpZ] * ChamberConfig.WarpAcross;
        var roll = ch[ChRoll] * ChamberConfig.RollAmplitude;
        var total = Far;
        var nearest = Far;
        var nearestAbove = 0f;
        inPassage = false;
        for (var i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            var own = Far;
            if (site.Box.Contains(cellX, cellY, cellZ))
            {
                foreach (var dome in site.Domes)
                {
                    var d = dome.Distance(x, y, z, roll, out var above);
                    own = SmoothMin(own, d);
                    if (d < nearest) (nearest, nearestAbove) = (d, above);
                }
                foreach (var shaft in site.Shafts)
                {
                    var d = shaft.Distance(x, y, z, out var above);
                    own = SmoothMin(own, d);
                    if (d < nearest) (nearest, nearestAbove) = (d, above);
                }
                total = SmoothMin(total, own);
            }
            siteDistance[i] = own;

            foreach (var passage in site.Passages)
            {
                if (!passage.Bounds.Contains(cellX, cellY, cellZ)) continue;
                var d = passage.Distance(x, y, z, out var above);
                if (d < 0f) inPassage = true;
                total = SmoothMin(total, d);
                if (d < nearest) (nearest, nearestAbove) = (d, above);
            }
        }
        if (total >= Far) return Far;

        // The wall and roof noise, faded in over the first blocks above the floor so the floor stays walkable
        var wall = Math.Clamp(nearestAbove * 0.25f, 0f, 1f);
        return total + ch[ChDetail] * ChamberConfig.DetailAmplitude * wall;
    }
}
