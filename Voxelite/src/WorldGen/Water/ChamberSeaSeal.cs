using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Chambers;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Keeps the sea fill out of the chamber caves. The fill floods every cave cell of a sea column under the sea level, so a
/// chamber reaching under a coast would hold water in its sea columns and air in its land columns: a wall of water that
/// pours into the room the moment the chunk loads. Instead a chamber stays dry under the sea, and every cell the fill
/// would flood beside it or over it (its four side neighbors and the one under it) is plugged with
/// <see cref="TerrainGenerator.RockBlock"/>, which the cave palette then dresses like any wall, so the flooded noise
/// caves around a chamber end in rock rather than in a waterfall. A chamber cell of this chunk is read from a carve of
/// the chunk in plain rock and one across a border from <see cref="ChamberCaves.CellAt"/>, its exact point twin, so both
/// sides of a seam plug the same cells. Only the fill (<see cref="ChunkTerrainFill"/>) uses it, one chunk at a time per
/// thread; it never generates a chunk, so no nested fill can reach its scratch.
/// </summary>
internal sealed class ChamberSeaSeal
{
    private static readonly (int X, int Y, int Z)[] Wet = [(1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0)];

    [ThreadStatic] private static ChamberSeaSeal? t_seal;

    private readonly ushort[] _scratch = new ushort[Chunk.BlockCount];
    private readonly ulong[] _open = new ulong[Chunk.BlockCount / 64];
    private readonly ulong[] _keep = new ulong[Chunk.BlockCount / 64];
    private readonly List<ChamberSite> _sites = [];
    private ColumnData _column = null!;
    private int _x0, _y0, _z0;
    private bool _carved;

    /// <summary>
    /// The seal for the chunk whose lowest corner is (x0, y0, z0), or null when no chamber can reach it or a cell
    /// beside it (every fill then floods as it always did).
    /// </summary>
    internal static ChamberSeaSeal? For(ColumnData column, int x0, int y0, int z0)
    {
        if (!ChamberCaves.Active) return null;
        var seal = t_seal ??= new ChamberSeaSeal();
        seal._sites.Clear();
        ChamberSites.Gather(new ChamberBox(x0 - 1, y0 - 1, z0 - 1, x0 + Chunk.Size, y0 + Chunk.Size, z0 + Chunk.Size), seal._sites);
        if (seal._sites.Count == 0) return null;
        (seal._column, seal._x0, seal._y0, seal._z0, seal._carved) = (column, x0, y0, z0, false);
        return seal;
    }

    /// <summary>What the sea fill writes into the open cell at local (x, y, z) in place of <paramref name="fluid"/>:
    /// air (left dry) in a chamber, rock beside or over one, the fluid elsewhere.</summary>
    internal ushort Fill(int x, int y, int z, ushort fluid)
    {
        if (IsChamber(x, y, z)) return BlockType.Air;
        foreach (var (dx, dy, dz) in Wet)
            if (IsChamber(x + dx, y + dy, z + dz))
                return TerrainGenerator.RockBlock;
        return fluid;
    }

    // Whether the chambers open local cell (x, y, z), which may lie one cell outside the chunk
    private bool IsChamber(int x, int y, int z)
    {
        if ((uint)x < Chunk.Size && (uint)y < Chunk.Size && (uint)z < Chunk.Size)
        {
            if (!_carved) Carve();
            var idx = Chunk.Idx(x, y, z);
            return (_open[idx >> 6] & (1UL << (idx & 63))) != 0;
        }
        int wx = _x0 + x, wy = _y0 + y, wz = _z0 + z;
        var column = (uint)x < Chunk.Size && (uint)z < Chunk.Size ? _column
            : ColumnCache.Get(wx >> Chunk.SizeShift, wz >> Chunk.SizeShift);
        var li = ((wx & Chunk.SizeMask) << Chunk.SizeShift) | (wz & Chunk.SizeMask);
        return ChamberCaves.CellAt(wx, wy, wz, column, li) == ChamberCell.Open;
    }

    // The chunk's chamber air: what the carve opens in a chunk of plain rock
    private void Carve()
    {
        Array.Fill(_scratch, TerrainGenerator.RockBlock);
        Array.Clear(_keep);
        Array.Clear(_open);
        ChamberCaves.Carve(_scratch, _column, _x0, _y0, _z0, _keep);
        for (var i = 0; i < _scratch.Length; i++)
            if (_scratch[i] == BlockType.Air)
                _open[i >> 6] |= 1UL << (i & 63);
        _carved = true;
    }
}
