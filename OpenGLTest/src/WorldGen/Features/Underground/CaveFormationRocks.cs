using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Gives a Dynamic world's cave formations the rock they grow from, once every stamp has laid its blocks (the cave
/// palette, the biome stone, the strata, the structures, hell's rooms): each chain, read from its root (the cell over a
/// stalactite's top, under a stalagmite's foot), wears the formations of that root's rock (<see
/// cref="CaveFormationGenerator.Family"/>), part for part. A root that is no rock itself but sits in one (an ore, a
/// crystal, a glowing accent: the family's <c>embedded</c> list) borrows the rock beside it; a root of anything else
/// (soil, sand, wood, a structure's blocks, or air where a later stamp cut the chain) takes the chain away, so nothing
/// is left as a stone point on a dirt ceiling or hanging from nothing. Each chain is shaped again for the length it has
/// now (a structure that owns part of its cells cuts it short: <see cref="VoxelEngine.WorldGen.Structures.StructureStamper"/>), ending in a
/// tip, or in a middle where it meets the other half of a column; the two halves keep their own roots' rocks. Reads and writes only the chunk's own cells; a chain whose root lies
/// outside the chunk (one touching its top or bottom layer) is left as it is, which the stamps never make.
/// </summary>
public static class CaveFormationRocks
{
    private const byte Hanging = 1;
    private const byte Standing = 2;

    // Per block id: whether it is a formation part and which way it grows, and whether it is set in a rock without
    // being one
    private static readonly byte[] KindOf;
    private static readonly bool[] Embedded;
    // The lowest and highest id of a part
    private static readonly ushort FirstPart = ushort.MaxValue;
    private static readonly ushort LastPart;

    static CaveFormationRocks()
    {
        var count = BlockType.ById.Length;
        KindOf = new byte[count];
        Embedded = new bool[count];
        var family = CaveFormationGenerator.Family;
        foreach (var rock in family.Rocks)
            for (var p = FormationPart.Tip; p <= FormationPart.Base; p++)
            {
                KindOf[CaveFormationGenerator.HangingPart(rock, p)] = Hanging;
                KindOf[CaveFormationGenerator.StandingPart(rock, p)] = Standing;
            }
        for (var id = 0; id < count; id++)
        {
            if (KindOf[id] == 0) continue;
            FirstPart = Math.Min(FirstPart, (ushort)id);
            LastPart = (ushort)id;
        }
        foreach (var tag in family.EmbeddedTags)
            foreach (var id in ContentRegistry.Tags[tag])
                if (id < count) Embedded[id] = true;
        foreach (var name in family.EmbeddedBlocks)
            Embedded[ContentRegistry.RequireBlock(name).Id] = true;
    }

    /// <summary>Whether <paramref name="id"/> is a stalactite or stalagmite part of any rock.</summary>
    public static bool IsPart(ushort id) => KindOf[id] != 0;

    /// <summary>Whether <paramref name="id"/> is no rock but sits in one (the family's <c>embedded</c> list).</summary>
    public static bool IsEmbedded(ushort id) => Embedded[id];

    /// <summary>Re-rocks or removes every formation chain of the chunk <paramref name="blocks"/>.</summary>
    public static void Apply(ushort[] blocks)
    {
        // Most chunks hold no part
        if (!blocks.AsSpan().ContainsAnyInRange(FirstPart, LastPart)) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            // Stalactites from the top down, each from its top cell, whose root is the cell over it
            for (var ly = Chunk.Size - 2; ly >= 0; ly--)
            {
                var i = Chunk.Idx(x, ly, z);
                if (KindOf[blocks[i]] != Hanging || KindOf[blocks[i + Chunk.Size]] == Hanging) continue;
                var end = ly;
                while (end > 0 && KindOf[blocks[Chunk.Idx(x, end - 1, z)]] == Hanging) end--;
                var meets = end > 0 && KindOf[blocks[Chunk.Idx(x, end - 1, z)]] == Standing;
                var rock = RockOf(blocks, x, ly + 1, z);
                var length = ly - end + 1;
                for (var k = 0; k < length; k++)
                    blocks[Chunk.Idx(x, ly - k, z)] = rock == 0 ? BlockType.Air
                        : CaveFormationGenerator.HangingPart(rock, Shape(k, length, meets));
                ly = end;
            }
            // Stalagmites from the bottom up, each from its foot, whose root is the cell under it
            for (var ly = 1; ly < Chunk.Size; ly++)
            {
                var i = Chunk.Idx(x, ly, z);
                if (KindOf[blocks[i]] != Standing || KindOf[blocks[i - Chunk.Size]] == Standing) continue;
                var end = ly;
                while (end < Chunk.Size - 1 && KindOf[blocks[Chunk.Idx(x, end + 1, z)]] == Standing) end++;
                var meets = end < Chunk.Size - 1 && KindOf[blocks[Chunk.Idx(x, end + 1, z)]] == Hanging;
                var rock = RockOf(blocks, x, ly - 1, z);
                var length = end - ly + 1;
                for (var k = 0; k < length; k++)
                    blocks[Chunk.Idx(x, ly + k, z)] = rock == 0 ? BlockType.Air
                        : CaveFormationGenerator.StandingPart(rock, Shape(k, length, meets));
                ly = end;
            }
        }
    }

    // The part k cells from the root of a chain `length` long: a column half where it meets the other half, else a
    // point ending in its tip, so a chain a structure cut short tapers again
    private static FormationPart Shape(int k, int length, bool meets) =>
        meets ? CaveFormationChains.ColumnPart(k, length) : CaveFormationChains.ChainPart(k, length);

    /// <summary>The rock a chain rooted at local cell (x, y, z) wears: the root's own when it has formations, the
    /// rock beside an embedded root, else none (0).</summary>
    public static ushort RockOf(ushort[] blocks, int x, int y, int z)
    {
        var root = blocks[Chunk.Idx(x, y, z)];
        if (CaveFormationGenerator.HasFamily(root)) return root;
        if (!Embedded[root]) return 0;
        foreach (var face in Chunk.CubeFaces)
        {
            int nx = x + (int)face.normal.X, ny = y + (int)face.normal.Y, nz = z + (int)face.normal.Z;
            if ((uint)nx >= Chunk.Size || (uint)ny >= Chunk.Size || (uint)nz >= Chunk.Size) continue;
            var beside = blocks[Chunk.Idx(nx, ny, nz)];
            if (CaveFormationGenerator.HasFamily(beside)) return beside;
        }
        return 0;
    }
}
