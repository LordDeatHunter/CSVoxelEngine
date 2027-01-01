using System;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// A pyramid's outer form, GL-free and pure: the stepped mass (each step <see cref="PyramidConfig.TierHeight"/> rows tall,
/// receding <see cref="PyramidConfig.TierInset"/>), the dune bank half burying the side <see cref="PyramidSite.SunkSide"/>
/// names, and the entrance's portico (a porch floor, a colonnade and a lintel roof) with the trench that leads up out of the
/// dunes to it. All of it is part of the heightmap (<see cref="ShapeColumn"/>, called by
/// <see cref="TerrainGenerator.Compute"/>), so the fill, the far LOD and the sun see the pyramid like any hill; the stamp
/// (<see cref="PyramidCells"/>) then lays its bricks and carves its rooms inside.
/// </summary>
internal static class PyramidShape
{
    /// <summary>How far the porch reaches out of the entrance face, and how far its colonnade stands from it.</summary>
    internal const int PorchDepth = 6;
    private const int PillarOut = 4;
    /// <summary>The porch's half-width across the entrance.</summary>
    internal const int PorchHalfWidth = 7;
    /// <summary>The lintel roof's row over the base (the pillars stand under it).</summary>
    internal const int LintelRise = 7;
    /// <summary>The colonnade's pillars, across the entrance.</summary>
    private static readonly int[] PillarV = [-6, -3, 3, 6];

    /// <summary>Whether (u, v) lies in the gatehouse: the solid brick front the porch backs onto. The steps recede over the
    /// entrance, so without it the ground of a sunken pyramid shows in the porch's back wall and the tunnel's ceiling.</summary>
    private static bool InGatehouse(PyramidSite s, int u, int v) =>
        u >= -s.HalfWidth && u < 0 && Math.Abs(v) <= PorchHalfWidth;

    /// <summary>The top of the stepped mass (and of the gatehouse up to the lintel) over column (<paramref name="u"/>,
    /// <paramref name="v"/>) of the local frame, or <see cref="int.MinValue"/> off the footprint.</summary>
    internal static int MassTop(PyramidSite s, int u, int v)
    {
        var c = Math.Max(Math.Abs(u), Math.Abs(v));
        if (c > s.HalfWidth) return int.MinValue;
        // The highest step whose half-width still covers the column
        var tier = Math.Min(s.Tiers - 1, (s.HalfWidth - c) / PyramidConfig.TierInset);
        var top = s.BaseY + (tier + 1) * PyramidConfig.TierHeight - 1;
        return InGatehouse(s, u, v) ? Math.Max(top, s.BaseY + LintelRise) : top;
    }

    /// <summary>Whether the stepped mass or its gatehouse holds cell (u, y, v).</summary>
    internal static bool InMass(PyramidSite s, int u, int y, int v)
    {
        if (y < s.BaseY || y > s.TopY) return false;
        if (y <= s.BaseY + LintelRise && InGatehouse(s, u, v)) return true;
        var tier = (y - s.BaseY) / PyramidConfig.TierHeight;
        return Math.Max(Math.Abs(u), Math.Abs(v)) <= s.HalfWidth - tier * PyramidConfig.TierInset;
    }

    /// <summary>The dune bank's top over (u, v), or <see cref="int.MinValue"/> off it: it climbs the buried face to half the
    /// pyramid's height and falls away over <see cref="PyramidConfig.DuneLength"/> with a ripple, fading off past the
    /// face's corners.</summary>
    internal static int DuneTop(PyramidSite s, int u, int v)
    {
        const float DuneSideFade = 34f;
        // Out along the buried side's normal (d, from the face) and across it (lateral)
        var (d, lateral) = s.SunkSide switch
        {
            0 => (u - s.HalfWidth, v),
            1 => (-v - s.HalfWidth, u),
            _ => (v - s.HalfWidth, u),
        };
        if (d > PyramidConfig.DuneLength || d < -s.HalfWidth / 2) return int.MinValue;
        // A long, gentle bank: flat-topped against the face, easing out to the toe, and easing off past the corners
        var along = d <= 0 ? 1f : 1f - MathUtils.SmoothStep(0f, PyramidConfig.DuneLength, d);
        var edge = Math.Abs(lateral) - (s.HalfWidth - 12);
        var across = edge <= 0 ? 1f : 1f - MathUtils.SmoothStep(0f, DuneSideFade, edge);
        if (across <= 0f) return int.MinValue;
        var ripple = MathF.Sin((u * 0.37f + v * 0.23f) + (s.Hash & 0xFF) * 0.1f) * 1.2f;
        var rise = s.Height * PyramidConfig.DuneRiseShare * along * across + ripple * along * across;
        return rise < 0.5f ? int.MinValue : s.BaseY + (int)MathF.Round(rise);
    }

    /// <summary>Whether (u, v) lies under the portico: the porch floor out in front of the entrance face.</summary>
    internal static bool InPortico(PyramidSite s, int u, int v) =>
        u < -s.HalfWidth && u >= -s.HalfWidth - PorchDepth && Math.Abs(v) <= PorchHalfWidth;

    /// <summary>Whether (u, v) lies under the lintel roof (the porch but its outermost row).</summary>
    internal static bool UnderLintel(PyramidSite s, int u, int v) =>
        u < -s.HalfWidth && u >= -s.HalfWidth - PorchDepth + 1 && Math.Abs(v) <= PorchHalfWidth;

    /// <summary>Whether (u, v) holds one of the colonnade's pillars.</summary>
    internal static bool IsPillar(PyramidSite s, int u, int v) =>
        u == -s.HalfWidth - PillarOut && Array.IndexOf(PillarV, v) >= 0;

    /// <summary>
    /// <see cref="TerrainGenerator.Compute"/>'s hook for column (x, z) of <paramref name="s"/>: the porch is pinned to the base
    /// (its lintel columns to the lintel's top), the approach trench caps the dunes in front of it on a gentle climb, and
    /// everywhere else the column rises to the stepped mass or the dune bank when either stands above it. Returns whether
    /// it changed the column; <paramref name="raisedBy"/> is how many rows it added (the soil the fill deepens).
    /// </summary>
    internal static bool ShapeColumn(PyramidSite s, int x, int z, ref int height, out int raisedBy)
    {
        raisedBy = 0;
        var (u, v) = s.ToLocal(x, z);
        if (InPortico(s, u, v))
        {
            var pinned = UnderLintel(s, u, v) ? s.BaseY + LintelRise : s.BaseY;
            raisedBy = Math.Max(0, pinned - height);
            var changed = pinned != height;
            height = pinned;
            return changed;
        }

        // The trench: in front of the porch, the ground may climb a row every two blocks out, so the entrance always
        // shows and a body walks down into it; it widens with the climb
        var beyond = -s.HalfWidth - PorchDepth - u;
        if (beyond > 0 && beyond <= PyramidConfig.ApproachLength + 8)
        {
            var cap = s.BaseY + beyond / 2 + Math.Max(0, Math.Abs(v) - PorchHalfWidth) / 2;
            if (Math.Abs(v) <= PorchHalfWidth + beyond && cap < height)
            {
                height = cap;
                return true;
            }
        }

        var top = Math.Max(MassTop(s, u, v), DuneTop(s, u, v));
        if (top <= height) return false;
        raisedBy = top - height;
        height = top;
        return true;
    }
}
