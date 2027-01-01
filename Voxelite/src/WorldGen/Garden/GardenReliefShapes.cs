using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// One material of a garden's uneven surface (<see cref="GardenRelief"/>) in the shapes it comes in: the whole block, half
/// blocks on the floor, under the ceiling and against each side, and steps either way up. <see cref="CellFor"/> picks the
/// one nearest to the eight half blocks a cell wants filled. Half block i lies toward +u where <c>i &amp; 1</c>, toward +v
/// where <c>i &amp; 2</c>, and in the upper half where <c>i &amp; 4</c>.
/// </summary>
internal sealed class GardenReliefShapes
{
    private const int Whole = 0xFF;
    private const int Lower = 0x0F;
    private const int Upper = 0xF0;

    // The half blocks against each local side, and the way there
    private static readonly (int Mask, int DU, int DV)[] Sides = [(0xAA, 1, 0), (0xCC, 0, 1), (0x55, -1, 0), (0x33, 0, -1)];

    private readonly (int Mask, ushort Block, int DU, int DV)[] _shapes;

    private GardenReliefShapes(ushort whole, ushort? slab = null, ushort? stairs = null, ushort? slabTop = null,
        ushort? stairsTop = null, ushort? panel = null)
    {
        // Of two shapes equally near the first wins
        var shapes = new List<(int, ushort, int, int)> { (Whole, whole, 0, 0) };
        foreach (var (mask, du, dv) in Sides)
        {
            if (stairs is { } step) shapes.Add((Lower | mask, step, du, dv));
            if (stairsTop is { } under) shapes.Add((Upper | mask, under, du, dv));
        }
        if (slab is { } low) shapes.Add((Lower, low, 0, 0));
        if (slabTop is { } high) shapes.Add((Upper, high, 0, 0));
        if (panel is { } side)
            foreach (var (mask, du, dv) in Sides) shapes.Add((mask, side, du, dv));
        shapes.Add((0, BlockType.Air, 0, 0));
        _shapes = [.. shapes];
    }

    internal static GardenReliefShapes Turf { get; } = new(GardenPalette.Turf, Id("garden_turf_slab"), Id("garden_turf_stairs"));

    private static readonly GardenReliefShapes Earth = Parted(GardenPalette.Earth, "garden_earth");
    // Fieldstones in earth: its part blocks are plain earth
    private static readonly GardenReliefShapes StonyEarth = Parted(GardenPalette.StonyEarth, "garden_earth");
    private static readonly GardenReliefShapes Cobble = Parted(GardenPalette.Cobble, "garden_cobble");
    // Leaves have a ragged edge of their own
    private static readonly GardenReliefShapes Leaves = new(GardenPalette.Leaves);

    /// <summary>The shapes of a wall block of <see cref="GardenWalls"/>.</summary>
    internal static GardenReliefShapes Of(ushort wall) =>
        wall == GardenPalette.Leaves ? Leaves
        : wall == GardenPalette.Cobble ? Cobble
        : wall == GardenPalette.StonyEarth ? StonyEarth
        : Earth;

    /// <summary>The packed cell nearest to <paramref name="octants"/>, or <see cref="StructureCell.None"/> for an open one.</summary>
    internal int CellFor(GardenSite site, int octants)
    {
        var best = _shapes[0];
        var least = int.MaxValue;
        foreach (var shape in _shapes)
        {
            var wrong = BitOperations.PopCount((uint)(shape.Mask ^ octants));
            if (wrong >= least) continue;
            least = wrong;
            best = shape;
        }
        return best.Mask == 0 ? StructureCell.None : GardenDressing.Turned(site, best.Block, best.DU, best.DV);
    }

    private static GardenReliefShapes Parted(ushort whole, string name) => new(whole, Id(name + "_slab"), Id(name + "_stairs"),
        Id(name + "_slab_top"), Id(name + "_stairs_top"), Id(name + "_panel"));

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
