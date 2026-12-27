using System;
using System.Collections.Generic;

namespace VoxelEngine.Content;

/// <summary>
/// The turf textures drawn as sheets of 3 by 3 tiles, collected from the blocks' <c>turfSheet</c> during
/// <see cref="ContentRegistry.Load"/>: the turf's top in the middle and around it what reaches onto the blocks beside it
/// (<c>GrassSpread</c>), as one drawing seen from above. <see cref="VoxelEngine.Graphics.TextureAtlas"/> cuts each into
/// nine tiles, the middle one under the texture's own name and the others under <see cref="CellName"/>. Read-only after load.
/// </summary>
public static class TurfSheets
{
    /// <summary>Tiles across and down a sheet.</summary>
    public const int Cells = 3;

    private static readonly string[] ColumnNames = ["_left", "", "_right"];
    private static readonly string[] RowNames = ["_top", "", "_bottom"];
    private static readonly List<string> Sheets = [];

    /// <summary>Every sheet's texture name.</summary>
    public static IReadOnlyList<string> All => Sheets;

    /// <summary>The atlas name of the tile in that column and row, from the top left: the texture's own in the middle,
    /// else with its side (<c>_left</c>, <c>_top</c>) or corner (<c>_top_left</c>).</summary>
    public static string CellName(string texture, int column, int row) => texture + RowNames[row] + ColumnNames[column];

    /// <summary>The atlas name of the tile on a block that has the turf (<paramref name="turfX"/>,
    /// <paramref name="turfZ"/>) blocks from it (-1, 0 or 1 each). An up face shows its texture with +X to the right
    /// and +Z to the top (<c>ChunkFaceTables.CropUv</c>), so a block with turf at its +X side lies left of it.</summary>
    public static string TileToward(string texture, int turfX, int turfZ) => CellName(texture, 1 - turfX, 1 + turfZ);

    internal static void Add(string texture, string path)
    {
        if (string.IsNullOrWhiteSpace(texture))
            throw new InvalidOperationException($"Block '{path}' has a turfSheet without a texture name.");
        if (!Sheets.Contains(texture)) Sheets.Add(texture);
    }

    internal static void Reset() => Sheets.Clear();
}
