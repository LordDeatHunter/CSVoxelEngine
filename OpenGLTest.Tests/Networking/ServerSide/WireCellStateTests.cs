using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// An untouched pebble pile travels as the explicit pile the server counts, so a client that cannot compute the
/// seed-keyed count (it never applies the server's seed) draws and predicts the same stones; everything else travels
/// as it is.
/// </summary>
public sealed class WireCellStateTests
{
    public WireCellStateTests() => TestContent.EnsureLoaded();

    private static BlockType MixedPile =>
        BlockType.Types.Values.First(t => t.Renderer == BlockRenderer.Pebbles && t.HasPileSecondary);

    [Fact]
    public void AnUntouchedPileGoesOutAsTheExplicitPileTheServerCounts()
    {
        var pile = MixedPile;
        var max = pile.StackMax >= 2 ? pile.StackMax : 3;
        for (var x = -40; x < 40; x += 3)
        for (var z = -40; z < 40; z += 7)
        {
            var sent = WireCellState.Resolve(x, 70, z, pile.Id, 0);
            Assert.True(PebbleGenerator.TryDecode(sent, max, out var total, out var obsidian));
            Assert.Equal(PebbleGenerator.CountAt(x, z), total);
            Assert.Equal(PebbleGenerator.ObsidianCountWithState(x, z, 0, max), obsidian);
        }
    }

    [Fact]
    public void AnUntouchedSnowCellGoesOutAsItsNaturalDepthWithTheSameCollision()
    {
        var snow = ContentRegistry.RequireBlock("snow");
        for (var x = -400; x < 400; x += 37)
        for (var z = -400; z < 400; z += 41)
        {
            var sent = WireCellState.Resolve(x, 90, z, snow.Id, 0);
            Assert.Equal(SnowShape.CountWithState(x, 90, z, 0, snow.StackMax), sent);
            // The explicit depth collides exactly as the server's bare cell does
            Assert.Equal(BlockType.IsSolidCell(snow.Id, 0), BlockType.IsSolidCell(snow.Id, sent));
        }
        // A cell someone stacked travels as it is
        Assert.Equal(5, WireCellState.Resolve(3, 90, 3, snow.Id, 5));
    }

    [Fact]
    public void AnExplicitPileAndEveryOtherBlockGoOutUnchanged()
    {
        var pile = MixedPile;
        var built = PebbleGenerator.StateFor(2, 1);
        Assert.Equal(built, WireCellState.Resolve(5, 70, 5, pile.Id, built));
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.Equal(0, WireCellState.Resolve(5, 70, 5, stone, 0));
        Assert.Equal(0, WireCellState.Resolve(5, 70, 5, BlockType.Air, 0));
    }

    [Fact]
    public void AChunkWithoutPilesIsSentAsItIsAndOneWithAPileGetsItsStateFilledIn()
    {
        var blocks = new ushort[Chunk.BlockCount];
        var plain = new ChunkSnapshot(blocks, null, null);
        Assert.Same(plain, WireCellState.ResolveChunk(plain, 1, 2, 3));

        var pile = MixedPile;
        blocks[Chunk.Idx(4, 5, 6)] = pile.Id;
        var piled = new ChunkSnapshot(blocks, null, null);
        var sent = WireCellState.ResolveChunk(piled, 1, 2, 3);
        Assert.NotNull(sent.State);
        Assert.Equal(WireCellState.Resolve(Chunk.Size + 4, 2 * Chunk.Size + 5, 3 * Chunk.Size + 6, pile.Id, 0),
            sent.State![Chunk.Idx(4, 5, 6)]);
        Assert.Null(piled.State);
    }
}
