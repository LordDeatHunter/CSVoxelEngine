using System;
using System.Collections.Generic;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// A Dynamic world's tall cave formations on hand-built rooms: nothing floats (every part hangs from or stands on rock
/// or the next part of its chain); no formation closes a two-high passage, and every one but a column leaves the
/// headroom open; a tall room grows longer points than a low one; columns fill their room, hanging half over standing
/// half; the stamp roots a stalactite exactly where the point query says, on both sides of a seam; and once the rock
/// pass has run, every part wears its root's rock, an ore root borrows the rock beside it, a root of no rock or a cut
/// chain leaves nothing, and a column's halves keep their own roots.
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

    // Stamped rooms re-rocked under a ceiling and floor of `rock`, as the fill does once every stamp is laid
    private static List<ushort[]> Rocked(string rock)
    {
        var host = ContentRegistry.RequireBlock(rock).Id;
        var rooms = new List<ushort[]>();
        foreach (var (blocks, _, _) in Stamped(Size - 3, span: 3))
        {
            for (var i = 0; i < blocks.Length; i++)
                if (blocks[i] == Stone) blocks[i] = host;
            CaveFormationRocks.Apply(blocks);
            rooms.Add(blocks);
        }
        return rooms;
    }

    [Theory]
    [InlineData("sandstone")]
    [InlineData("basalt")]
    [InlineData("hellrock")]
    [InlineData("frost_stone")]
    public void EveryPartOfAChainWearsItsRootsRock(string rock)
    {
        var host = ContentRegistry.RequireBlock(rock).Id;
        var seen = new HashSet<ushort>();
        foreach (var blocks in Rocked(rock))
            foreach (var id in blocks)
                if (IsPart(id)) seen.Add(id);
        foreach (var part in Enum.GetValues<FormationPart>())
        {
            Assert.Contains(CaveFormationGenerator.HangingPart(host, part), seen);
            Assert.Contains(CaveFormationGenerator.StandingPart(host, part), seen);
        }
        foreach (var id in seen)
            Assert.True(id == CaveFormationGenerator.HangingPart(host, PartOf(id)) || id == CaveFormationGenerator.StandingPart(host, PartOf(id)),
                $"{BlockType.ById[id]!.Name} grew on {rock}");
    }

    [Theory]
    [InlineData("dirt")]
    [InlineData("sand")]
    [InlineData("oak_planks")]
    public void ARootThatIsNoRockGrowsNoFormation(string notRock)
    {
        foreach (var blocks in Rocked(notRock))
            Assert.DoesNotContain(blocks, IsPart);
    }

    [Fact]
    public void AnOreOrCrystalRootBorrowsTheRockBesideIt()
    {
        // A sandstone ceiling studded with ore: a stalactite under an ore cell wears sandstone, never stone or nothing
        var sandstone = ContentRegistry.RequireBlock("sandstone").Id;
        var ore = ContentRegistry.RequireBlock("coal_ore").Id;
        var blocks = Room(6, sandstone);
        blocks[Chunk.Idx(5, FloorY + 7, 5)] = ore;
        blocks[Chunk.Idx(5, FloorY + 6, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Middle);
        blocks[Chunk.Idx(5, FloorY + 5, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Tip);
        CaveFormationRocks.Apply(blocks);
        Assert.Equal(CaveFormationGenerator.HangingPart(sandstone, FormationPart.Middle), blocks[Chunk.Idx(5, FloorY + 6, 5)]);
        Assert.Equal(CaveFormationGenerator.HangingPart(sandstone, FormationPart.Tip), blocks[Chunk.Idx(5, FloorY + 5, 5)]);
    }

    [Fact]
    public void AChainCutFromItsRootGoesWhole()
    {
        // A later stamp emptied the cell between a stalactite's middle and the rock: nothing is left hanging
        var blocks = Room(6, Stone);
        blocks[Chunk.Idx(5, FloorY + 5, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Middle);
        blocks[Chunk.Idx(5, FloorY + 4, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Tip);
        CaveFormationRocks.Apply(blocks);
        Assert.DoesNotContain(blocks, IsPart);
    }

    [Fact]
    public void AChainCutShortTapersToATipAgain()
    {
        // A structure took the lower half of a four-cell stalactite: what still hangs ends in a tip, not a cut middle
        var blocks = Room(8, Stone);
        var top = FloorY + 8;
        blocks[Chunk.Idx(5, top, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Base);
        blocks[Chunk.Idx(5, top - 1, 5)] = CaveFormationGenerator.HangingPart(Stone, FormationPart.Middle);
        CaveFormationRocks.Apply(blocks);
        Assert.Equal(CaveFormationGenerator.HangingPart(Stone, CaveFormationChains.ChainPart(0, 2)), blocks[Chunk.Idx(5, top, 5)]);
        Assert.Equal(CaveFormationGenerator.HangingPart(Stone, FormationPart.Tip), blocks[Chunk.Idx(5, top - 1, 5)]);
    }

    [Fact]
    public void EachHalfOfAColumnKeepsItsOwnRootsRock()
    {
        var sandstone = ContentRegistry.RequireBlock("sandstone").Id;
        var basalt = ContentRegistry.RequireBlock("basalt").Id;
        var blocks = Room(4, sandstone);
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
            blocks[Chunk.Idx(x, FloorY, z)] = basalt;
        for (var k = 0; k < 2; k++)
        {
            blocks[Chunk.Idx(5, FloorY + 4 - k, 5)] = CaveFormationGenerator.HangingPart(Stone, CaveFormationChains.ColumnPart(k, 2));
            blocks[Chunk.Idx(5, FloorY + 1 + k, 5)] = CaveFormationGenerator.StandingPart(Stone, CaveFormationChains.ColumnPart(k, 2));
        }
        CaveFormationRocks.Apply(blocks);
        Assert.Equal(CaveFormationGenerator.HangingPart(sandstone, FormationPart.Base), blocks[Chunk.Idx(5, FloorY + 4, 5)]);
        Assert.Equal(CaveFormationGenerator.StandingPart(basalt, FormationPart.Middle), blocks[Chunk.Idx(5, FloorY + 2, 5)]);
    }

    private static FormationPart PartOf(ushort id)
    {
        foreach (var rock in CaveFormationGenerator.Family.Rocks)
        foreach (var part in Enum.GetValues<FormationPart>())
            if (CaveFormationGenerator.HangingPart(rock, part) == id || CaveFormationGenerator.StandingPart(rock, part) == id)
                return part;
        throw new InvalidOperationException($"{id} is no formation part");
    }
}
