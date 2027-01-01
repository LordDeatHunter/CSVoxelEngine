using System;
using System.Collections.Generic;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>A Dynamic world's tall cave formations on hand-built rooms.</summary>
public sealed class CaveFormationChainTests
{
    private const int Size = Chunk.Size;
    private const int FloorY = 1;     // the floor rock's local y; the room starts one above

    public CaveFormationChainTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    private static ColumnData DeepColumn()
    {
        var heights = new int[Size * Size];
        Array.Fill(heights, 400);
        return new ColumnData(heights, new byte[heights.Length], new float[heights.Length], new float[heights.Length]);
    }

    // A chunk of rock with a room `height` cells high across all of it, from FloorY + 1 up
    private static ushort[] Room(int height, ushort rock)
    {
        var blocks = new ushort[Chunk.BlockCount];
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
            blocks[Chunk.Idx(x, y, z)] = y > FloorY && y <= FloorY + height ? BlockType.Air : rock;
        return blocks;
    }

    private static bool IsPart(ushort id) => BlockType.ById[id]?.SupportKin is "stalactite" or "stalagmite";

    // Stamps a grid of rooms of `height` at chunk (cx, 0, cz) for many chunks, yielding each stamped chunk
    private static IEnumerable<(ushort[] Blocks, int Cx, int Cz)> Stamped(int height, int span = 6,
        ushort? rock = null)
    {
        var column = DeepColumn();
        for (var cx = 0; cx < span; cx++)
        for (var cz = 0; cz < span; cz++)
        {
            var blocks = Room(height, rock ?? Stone);
            CaveFormationChains.Stamp(blocks, column, cx * Size, 0, cz * Size);
            yield return (blocks, cx, cz);
        }
    }

    [Fact]
    public void NoPartFloats()
    {
        for (var height = 1; height <= Size - 3; height++)
        foreach (var (blocks, _, _) in Stamped(height, span: 3))
            for (var i = 0; i < blocks.Length; i++)
            {
                var id = blocks[i];
                if (!IsPart(id)) continue;
                var type = BlockType.ById[id]!;
                var holder = blocks[type.SupportAbove ? i + Size : i - Size];
                Assert.True(BlockSupport.CanHold(id, holder, 0), $"{type.Name} in a room {height} high has nothing holding it");
            }
    }

    [Fact]
    public void TheStampRootsAStalactiteExactlyWhereThePointQuerySaysAcrossSeams()
    {
        const int height = 8;
        var ceiling = FloorY + height;
        foreach (var (blocks, cx, cz) in Stamped(height))
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            {
                var hangs = BlockType.ById[blocks[Chunk.Idx(x, ceiling, z)]] is { SupportAbove: true };
                Assert.Equal(CaveFormationChains.HasHangingRoot(cx * Size + x, ceiling, cz * Size + z), hangs);
            }
    }
}
