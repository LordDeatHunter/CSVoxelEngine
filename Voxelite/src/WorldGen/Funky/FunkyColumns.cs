using System;

namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// The funky terrain's solid cells of one chunk column (<see cref="FunkyTerrain.Build"/>), every array indexed
/// (x &lt;&lt; Chunk.SizeShift) | z like <see cref="ColumnData"/>'s. A column's band is the 128 cells from
/// <see cref="Base"/> up: bit k of <see cref="Solid"/> is the cell at <c>Base + k</c>. Below the band every cell is
/// solid and above it every cell is air; a column whose mask is 0 is plain heightmap terrain and ignores its base.
/// Only <see cref="TerrainGenerator.Compute"/> builds one, and only for a chunk column that holds a funky column.
/// </summary>
public sealed class FunkyColumns
{
    /// <summary>The lowest y of each column's band.</summary>
    internal readonly int[] Base;

    /// <summary>The solid cells of each column's band, bit 0 at <see cref="Base"/>; bit 0 is always set in a funky column.</summary>
    internal readonly UInt128[] Solid;

    /// <summary>The lowest band base among the funky columns: no hollow of this chunk column reaches below it.</summary>
    internal readonly int LowestBase;

    /// <summary>
    /// The columns whose band is sealed rock no carver or underground stamp may open (a mega arch's pillars and roof,
    /// see <see cref="ColumnData.CarveTop"/>), or null when none is.
    /// </summary>
    internal readonly bool[]? Sealed;

    /// <summary>
    /// What each column's band wears in place of its own cover rule (<see cref="BandCover"/>: a worldgen anomaly's
    /// earth or bare rock), or null when every column keeps its own.
    /// </summary>
    internal readonly BandCover[]? Cover;

    /// <summary>
    /// The biome of the ground under each column's band where the band belongs to another land (a cliff prow's, whose land is
    /// the column's own in <see cref="ColumnData.Biomes"/>), or null when no band does.
    /// </summary>
    internal readonly Biome[]? Ground;

    internal FunkyColumns(int[] bandBase, UInt128[] solid, int lowestBase, bool[]? sealedColumns = null,
        BandCover[]? cover = null, Biome[]? ground = null)
    {
        Base = bandBase;
        Solid = solid;
        LowestBase = lowestBase;
        Sealed = sealedColumns;
        Cover = cover;
        Ground = ground;
    }

    /// <summary>The highest solid cell of a band (bit 0 must be set).</summary>
    internal static int TopOf(int bandBase, UInt128 solid) => bandBase + 127 - (int)UInt128.LeadingZeroCount(solid);

    /// <summary>
    /// How many solid cells stand right above <paramref name="y"/> before the first air, in a column whose band
    /// starts at <paramref name="bandBase"/>: 0 for an exposed top. Only meaningful for a solid <paramref name="y"/>
    /// at or below the band's top.
    /// </summary>
    internal static int CoverAbove(int bandBase, UInt128 solid, int y)
    {
        var k = y - bandBase;
        if (k < 0) return -k + CoverAbove(bandBase, solid, bandBase);
        if (k >= 127) return 0;
        return (int)UInt128.TrailingZeroCount(~(solid >> (k + 1)));
    }

    /// <summary>
    /// How many solid cells stand right below <paramref name="y"/> before the first air, in a column whose band
    /// starts at <paramref name="bandBase"/>: 0 for the bottom cell of an overhang, and at least
    /// <c>y - bandBase</c> for a cell standing on the ground under the band.
    /// </summary>
    internal static int SolidBelow(int bandBase, UInt128 solid, int y)
    {
        var k = y - bandBase;
        if (k <= 0) return int.MaxValue;
        var run = (int)UInt128.LeadingZeroCount(~(solid << (128 - k)));
        return run >= k ? int.MaxValue : run;
    }

    /// <summary>Whether <paramref name="y"/> is solid in the band (below it is solid, above it is air).</summary>
    internal static bool IsSolid(int bandBase, UInt128 solid, int y)
    {
        var k = y - bandBase;
        if (k < 0) return true;
        return k < 128 && ((solid >> k) & UInt128.One) != UInt128.Zero;
    }
}
