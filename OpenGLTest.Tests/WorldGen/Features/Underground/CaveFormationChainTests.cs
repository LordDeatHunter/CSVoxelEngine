using System;
using System.Collections.Generic;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// A Dynamic world's tall cave formations on hand-built rooms: nothing floats (every part hangs from or stands on rock
/// or the next part of its chain); no formation closes a two-high passage, and every one but a column leaves the
/// headroom open; a tall room grows longer points than a low one; columns fill their room, hanging half over standing
/// half; the stamp roots a stalactite exactly where the point query says, on both sides of a seam; and an echo cave's
/// formations take its rock.
/// </summary>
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
        ushort? rock = null, CaveBiomeMap? caves = null)
    {
        var column = DeepColumn();
        for (var cx = 0; cx < span; cx++)
        for (var cz = 0; cz < span; cz++)
        {
            var blocks = Room(height, rock ?? Stone);
            CaveFormationChains.Stamp(blocks, column, caves, cx * Size, 0, cz * Size);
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
    public void NoFormationClosesAPassageAndOnlyAColumnFillsItsRoom()
    {
        foreach (var (blocks, _, _) in Stamped(CaveLifeConfig.FormationHeadroom))
            Assert.DoesNotContain(blocks, IsPart);

        for (var height = CaveLifeConfig.FormationHeadroom + 1; height <= Size - 3; height++)
        foreach (var (blocks, _, _) in Stamped(height, span: 3))
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            {
                var open = 0;
                for (var y = FloorY + 1; y <= FloorY + height; y++)
                    if (blocks[Chunk.Idx(x, y, z)] == BlockType.Air) open++;
                if (open == 0) continue; // a column
                Assert.True(open >= CaveLifeConfig.FormationHeadroom, $"a room {height} high keeps {open} cells open");
            }
    }

    // The longest hanging run in rooms of `height`
    private static int LongestHanging(int height)
    {
        var longest = 0;
        foreach (var (blocks, _, _) in Stamped(height))
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            {
                var run = 0;
                for (var y = FloorY + height; y > FloorY && BlockType.ById[blocks[Chunk.Idx(x, y, z)]] is { SupportAbove: true } t
                                               && IsPart(t.Id); y--)
                    run++;
                if (run < height) longest = Math.Max(longest, run);
            }
        return longest;
    }

    [Fact]
    public void ATallHallGrowsLongerPointsThanALowPassage()
    {
        var low = LongestHanging(CaveLifeConfig.FormationHeadroom + 1);
        var tall = LongestHanging(Size - 3);
        Assert.True(low >= 1, "a low room grows no points at all");
        Assert.True(tall > low + 1, $"the longest point in a tall hall is {tall}, in a low passage {low}");
    }

    [Fact]
    public void AColumnFillsItsRoomHangingHalfOverStandingHalf()
    {
        var columns = 0;
        for (var height = CaveLifeConfig.FormationColumnMinHeight; height <= Size - 3; height++)
        foreach (var (blocks, _, _) in Stamped(height, span: 3))
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            {
                var full = true;
                for (var y = FloorY + 1; y <= FloorY + height && full; y++)
                    full = IsPart(blocks[Chunk.Idx(x, y, z)]);
                if (!full) continue;
                columns++;
                // Hanging parts above, standing ones below, and no tip: the halves meet at their middles
                var turned = false;
                for (var y = FloorY + height; y > FloorY; y--)
                {
                    var type = BlockType.ById[blocks[Chunk.Idx(x, y, z)]]!;
                    if (!type.SupportAbove) turned = true;
                    Assert.Equal(!turned, type.SupportAbove);
                    Assert.NotEqual(CaveFormationGenerator.StalactiteBlock, type.Id);
                    Assert.NotEqual(CaveFormationGenerator.StalagmiteBlock, type.Id);
                }
            }
        Assert.True(columns > 0, "no room grew a column");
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

    [Fact]
    public void FormationsClusterWithBareCavesBetween()
    {
        // Over a wide room the roots bunch: a ceiling cell beside a root is far likelier to root than any cell
        const int height = 8;
        var ceiling = FloorY + height;
        var roots = new HashSet<(int, int)>();
        foreach (var (blocks, cx, cz) in Stamped(height, span: 10))
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
                if (BlockType.ById[blocks[Chunk.Idx(x, ceiling, z)]] is { SupportAbove: true })
                    roots.Add((cx * Size + x, cz * Size + z));
        var overall = (double)roots.Count / (10 * Size * 10 * Size);
        var near = 0;
        var tried = 0;
        foreach (var (x, z) in roots)
            for (var dx = -2; dx <= 2; dx++)
            for (var dz = -2; dz <= 2; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                tried++;
                if (roots.Contains((x + dx, z + dz))) near++;
            }
        Assert.True((double)near / tried > 2 * overall, $"near a root {near / (double)tried:P1}, anywhere {overall:P1}");
    }

    [Theory]
    [InlineData(CaveBiome.FrozenEcho, "frost_stone")]
    [InlineData(CaveBiome.DesertEcho, "sandstone")]
    public void AnEchoCavesFormationsTakeItsRockInEveryPart(CaveBiome biome, string rock)
    {
        var map = new CaveBiomeMap();
        Array.Fill(map.Cells, (byte)biome);
        map.Recount();
        var host = ContentRegistry.RequireBlock(rock).Id;
        var parts = new HashSet<ushort>();
        foreach (var (blocks, _, _) in Stamped(Size - 3, caves: map))
            foreach (var id in blocks)
                if (IsPart(id)) parts.Add(id);
        foreach (var part in Enum.GetValues<FormationPart>())
        {
            Assert.Contains(CaveFormationGenerator.HangingPart(host, part), parts);
            Assert.Contains(CaveFormationGenerator.StandingPart(host, part), parts);
        }
        Assert.DoesNotContain(CaveFormationGenerator.StalactiteBlock, parts);
    }
}
