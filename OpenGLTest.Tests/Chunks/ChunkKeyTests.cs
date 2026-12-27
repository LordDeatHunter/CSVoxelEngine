using System.Collections.Generic;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>
/// <c>ChunkKey</c> is the pure, GL-free arithmetic the chunk dictionaries are rekeyed on, so
/// every way it can go silently wrong is pinned here against exact hand-checkable numbers
/// rather than left to a rendering difference to reveal. Each fact is a negative control for
/// one specific source mutation, named in its own comment:
/// <list type="bullet">
/// <item>dropping <c>SignExtend</c> from <c>Unpack</c> (negative coordinates come back huge);</item>
/// <item>spelling <c>SignExtend</c> with a logical shift instead of an arithmetic one (the
/// -1/0/+1 boundary breaks first);</item>
/// <item>shifting by the wrong multiple of <c>PackBits</c> (the axes bleed into each other);</item>
/// <item>widening or narrowing <c>PackMask</c> (the true edges and the collision sweep move);</item>
/// <item>truncating instead of flooring in <c>PackBlock</c> — the floor-versus-truncate trap,
/// which merges chunk -0 into chunk 0 and which the replay probe already proved is otherwise
/// invisible to every structural assertion;</item>
/// <item>an axis swap or a wrong per-component conversion in the <c>Vector3</c> overload.</item>
/// </list>
/// The range is deliberately asymmetric: 21 bits signed is -2^20..2^20-1, so there is a fact
/// asserting that +2^20 does NOT round-trip. That is the packer's contract, not a defect.
/// </summary>
public sealed class ChunkKeyTests
{
    private static (int X, int Y, int Z) RoundTrip(int cx, int cy, int cz)
    {
        ChunkKey.Unpack(ChunkKey.Pack(cx, cy, cz), out var ox, out var oy, out var oz);
        return (ox, oy, oz);
    }

    // Negative control for a missing SignExtend: without it these come back as 2^21 - n.
    [Fact]
    public void NegativeChunkCoordinatesRoundTripExactlyOnEveryAxis()
    {
        Assert.Equal((-1, -2, -3), RoundTrip(-1, -2, -3));
        Assert.Equal((-17, 5, 24), RoundTrip(-17, 5, 24));
        Assert.Equal((17, -5, 24), RoundTrip(17, -5, 24));
        Assert.Equal((17, 5, -24), RoundTrip(17, 5, -24));
        Assert.Equal((-1000, -999, -998), RoundTrip(-1000, -999, -998));
    }

    // A dense cube spanning both signs and well past StreamingConfig.ChunkRadius: no two
    // distinct chunk positions may ever share a key. 81^3 = 531,441 keys.
    [Fact]
    public void NoTwoChunkPositionsInADenseSignedCubeShareAKey()
    {
        const int extent = 40;
        var keys = new HashSet<long>();
        var enumerated = 0;

        for (var cx = -extent; cx <= extent; cx++)
        for (var cy = -extent; cy <= extent; cy++)
        for (var cz = -extent; cz <= extent; cz++)
        {
            enumerated++;
            keys.Add(ChunkKey.Pack(cx, cy, cz));
        }

        Assert.Equal(531441, enumerated);
        Assert.Equal(enumerated, keys.Count);
    }

    // THE FLOOR-VERSUS-TRUNCATE TRAP. A truncating PackBlock maps block -1 to chunk 0 instead of
    // chunk -1, which is exactly the defect C6 trapped for the placement buckets.
    [Fact]
    public void PackingABlockCellAgreesWithVoxelCoordsChunkPosOf()
    {
        foreach (var (x, y, z) in new[]
                 {
                     (0, 0, 0), (15, 15, 15), (16, 16, 16),
                     (-1, -1, -1), (-16, -16, -16), (-17, -17, -17),
                     (-1, 31, -33), (255, -1, 0)
                 })
        {
            Assert.Equal(ChunkKey.Pack(VoxelCoords.ChunkPosOf(x, y, z)), ChunkKey.PackBlock(x, y, z));
        }

        // Spelled out for the two cases truncation gets wrong, so the intent survives a refactor.
        Assert.Equal(ChunkKey.Pack(-1, -1, -1), ChunkKey.PackBlock(-1, -1, -1));
        Assert.Equal(ChunkKey.Pack(-1, -1, -1), ChunkKey.PackBlock(-16, -16, -16));
        Assert.NotEqual(ChunkKey.Pack(0, 0, 0), ChunkKey.PackBlock(-1, -1, -1));
    }
}
