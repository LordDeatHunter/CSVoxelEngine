using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Fossils;

/// <summary>
/// The old bones of one dinosaur in the rock: a skull or a rib cage of <c>old_bone</c>, small for a raptor and a pterodactyl
/// and large for a triceratops and a T-rex, with two cells of <c>&lt;dinosaur&gt;_fossil</c> in it that give its parts. A pure
/// function of the site and its hash (<see cref="FossilSites"/>), stamped by every chunk it crosses.
/// </summary>
internal sealed class FossilFind
{
    /// <summary>How far a find's cells reach from its site's column, and how high over its lowest.</summary>
    internal const int Reach = 5;
    internal const int Height = 4;

    private static readonly ushort OldBone = ContentRegistry.RequireBlock("old_bone").Id;

    // The dinosaurs in the order of their shares in FossilConfig, the two small ones first
    private static readonly ushort[] Cores =
    [
        ContentRegistry.RequireBlock("raptor_fossil").Id, ContentRegistry.RequireBlock("pterodactyl_fossil").Id,
        ContentRegistry.RequireBlock("triceratops_fossil").Id, ContentRegistry.RequireBlock("trex_fossil").Id,
    ];

    // The ribs of a cage on one side of its spine, (across, up), each face-joined to the next
    private static readonly (int Across, int Up)[] SmallRib = [(1, 0), (2, 0), (2, 1), (2, 2), (1, 2)];
    private static readonly (int Across, int Up)[] LargeRib = [(1, 0), (2, 0), (2, 1), (3, 1), (3, 2), (3, 3), (2, 3)];

    private readonly List<(int X, int Y, int Z, ushort Block)> _cells = [];
    private readonly int _x, _y, _z, _dirX, _dirZ;

    private FossilFind(int x, int y, int z, int heading)
    {
        (_x, _y, _z) = (x, y, z);
        (_dirX, _dirZ) = heading switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
    }

    /// <summary>Its cells in the world: bone, fossil, or air for an eye or a mouth.</summary>
    internal IReadOnlyList<(int X, int Y, int Z, ushort Block)> Cells => _cells;

    /// <summary>The site: the middle column and the lowest row.</summary>
    internal (int X, int Y, int Z) Site => (_x, _y, _z);

    /// <summary>The dinosaur a roll of 0..1 picks, an index for the builders; only the two small ones when
    /// <paramref name="small"/>.</summary>
    internal static int Pick(float roll, bool small)
    {
        if (small) return roll < FossilConfig.RaptorShare / (FossilConfig.RaptorShare + FossilConfig.PterodactylShare) ? 0 : 1;
        if (roll < FossilConfig.RaptorShare) return 0;
        roll -= FossilConfig.RaptorShare;
        if (roll < FossilConfig.PterodactylShare) return 1;
        return roll - FossilConfig.PterodactylShare < FossilConfig.TriceratopsShare ? 2 : 3;
    }

    /// <summary>A skull whose snout points along <paramref name="heading"/>, its lower jaw at <paramref name="y"/>.</summary>
    internal static FossilFind Skull(int dinosaur, int x, int y, int z, int heading)
    {
        var find = new FossilFind(x, y, z, heading);
        var core = Cores[dinosaur];
        var large = dinosaur >= 2;
        // The snout's end and the brow's, from the site's column
        var (back, tip, brow) = large ? (-2, 3, 1) : (-1, 1, 0);
        for (var along = back; along <= tip; along++)
        for (var across = -1; across <= 1; across++)
        {
            var side = across != 0;
            find.Add(along, 0, across, OldBone);
            // Teeth and the hinge of the jaw, with the mouth open between them; a small one has no room for a mouth
            if (large) find.Add(along, 1, across, along == back || side && (along - back) % 2 == 1 ? OldBone : BlockType.Air);
            var over = large ? 2 : 1;
            find.Add(along, over, across, !large && side && along == 0 ? BlockType.Air : OldBone);
            if (along <= brow) find.Add(along, over + 1, across, large && side && along == 0 ? BlockType.Air : OldBone);
        }
        find.Add(large ? tip : back, large ? 2 : 1, 0, core);
        find.Add(brow, large ? 3 : 2, 0, core);
        return find;
    }

    /// <summary>A rib cage lying on its back, its spine along <paramref name="heading"/> at <paramref name="y"/> and a few of
    /// its ribs broken off as <paramref name="hash"/> has it.</summary>
    internal static FossilFind Ribs(int dinosaur, int x, int y, int z, int heading, ulong hash)
    {
        var find = new FossilFind(x, y, z, heading);
        var large = dinosaur >= 2;
        var half = large ? 4 : 2;
        var rib = large ? LargeRib : SmallRib;
        for (var along = -half; along <= half; along++)
        {
            find.Add(along, 0, 0, along == 0 || along == half ? Cores[dinosaur] : OldBone);
            if ((along + half) % 2 != 0) continue;
            for (var side = -1; side <= 1; side += 2)
            {
                // Whole, or snapped a cell or more short of its tip
                var left = rib.Length - (int)(hash & 3) % 3;
                hash >>= 2;
                for (var i = 0; i < left; i++) find.Add(along, rib[i].Up, rib[i].Across * side, OldBone);
            }
        }
        return find;
    }

    /// <summary>Writes the find's cells inside the chunk over rock, plants and air, never over a fluid.</summary>
    internal void Write(ushort[] blocks, byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (_y > worldY0 + Chunk.SizeMask || _y + Height < worldY0 || _x + Reach < worldX0 || _x - Reach > worldX0 + Chunk.SizeMask
            || _z + Reach < worldZ0 || _z - Reach > worldZ0 + Chunk.SizeMask) return;
        foreach (var (x, y, z, block) in _cells)
        {
            // What grew on the ground here lost it, up to the top of the bones
            for (var up = y; up <= _y + Height; up++)
                if (IndexOf(x, up, z) is >= 0 and var above && !BlockType.IsSolid(blocks[above]) && !BlockType.IsFluid(blocks[above]))
                    Set(above, BlockType.Air);
        }
        foreach (var (x, y, z, block) in _cells)
            if (IndexOf(x, y, z) is >= 0 and var i && !BlockType.IsFluid(blocks[i]))
                Set(i, block);

        void Set(int i, ushort block)
        {
            blocks[i] = block;
            if (state != null) state[i] = 0;
        }

        int IndexOf(int x, int y, int z)
        {
            int lx = x - worldX0, ly = y - worldY0, lz = z - worldZ0;
            return (uint)lx < Chunk.Size && (uint)ly < Chunk.Size && (uint)lz < Chunk.Size ? Chunk.Idx(lx, ly, lz) : -1;
        }
    }

    private void Add(int along, int up, int across, ushort block)
    {
        var cell = (X: _x + _dirX * along - _dirZ * across, Y: _y + up, Z: _z + _dirZ * along + _dirX * across, block);
        var index = _cells.FindIndex(c => c.X == cell.X && c.Y == cell.Y && c.Z == cell.Z);
        if (index < 0) _cells.Add(cell);
        else _cells[index] = cell;
    }
}
