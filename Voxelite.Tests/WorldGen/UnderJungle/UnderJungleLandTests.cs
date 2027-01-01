using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.UnderJungle;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.UnderJungle;

/// <summary>The underground jungle's rules over generated land (Dynamic, the profile that digs it).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class UnderJungleLandTests : IDisposable
{
    public UnderJungleLandTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static (int X, int Y, int Z) Open(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        Assert.True(UnderJungleLand.TryFindNearest(0, 0, UnderJungleConfig.LocateRings, out var floor), $"no land on seed {seed}");
        return floor;
    }

    [Fact]
    public void TheLandIsTheSameFromEitherSideOfAChunkBorderAndAfterAReset()
    {
        var at = Open(7);
        int cx = at.X >> Chunk.SizeShift, cz = at.Z >> Chunk.SizeShift;
        var before = new List<LandColumn>();
        for (var x = cx - 4; x <= cx + 4; x++)
        for (var z = cz - 4; z <= cz + 4; z++)
        {
            LandChunk here = LandChunk.Get(x, z), east = LandChunk.Get(x + 1, z), south = LandChunk.Get(x, z + 1);
            for (var i = 0; i < Chunk.Size; i++)
            {
                Assert.Equal(east[0, i], here[Chunk.Size, i]);
                Assert.Equal(south[i, 0], here[i, Chunk.Size]);
                before.Add(here[i, i]);
            }
        }

        // Another seed in between, then the same land asked for in the opposite order
        Open(42);
        WorldSeed.Apply(7, WorldGenProfile.Dynamic);
        var n = before.Count;
        for (var x = cx + 4; x >= cx - 4; x--)
        for (var z = cz + 4; z >= cz - 4; z--)
        for (var i = Chunk.SizeMask; i >= 0; i--)
            Assert.Equal(before[--n], LandChunk.Get(x, z)[i, i]);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(1337)]
    public void AHallCanBeWalkedToFromEveryHallBesideIt(int seed)
    {
        var from = Open(seed);
        int cellX = JungleHalls.CellOf(from.X), cellZ = JungleHalls.CellOf(from.Z);
        var reached = Walk(from, 3 * UnderJungleConfig.CellSize / 2 + UnderJungleConfig.CellMargin);
        var neighbors = 0;
        foreach (var (dx, dz) in Sides)
        {
            if (JungleHalls.At(cellX + dx, cellZ + dz) is not { } hall) continue;
            neighbors++;
            Assert.True(IsReached(reached, (int)hall.X, (int)hall.Z), $"seed {seed}: no way on foot to the hall at ({hall.X}, {hall.Z})");
        }
        Assert.True(neighbors > 0, $"seed {seed}: the hall stands alone");
    }

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // Every column a body can walk, jump or swim to over whole ground, a block up or down at a time
    private static HashSet<(int, int)> Walk((int X, int Y, int Z) from, int limit)
    {
        var seen = new HashSet<(int, int)> { (from.X, from.Z) };
        var queue = new Queue<(int X, int Z)>([(from.X, from.Z)]);
        while (queue.TryDequeue(out var at))
        {
            var here = UnderJungleLand.ColumnAt(at.X, at.Z);
            foreach (var (dx, dz) in Sides)
            {
                int x = at.X + dx, z = at.Z + dz;
                if (Math.Abs(x - from.X) > limit || Math.Abs(z - from.Z) > limit || seen.Contains((x, z))) continue;
                var next = UnderJungleLand.ColumnAt(x, z);
                if (!next.IsOpen || !next.HasWater && !UnderJungleLand.IsOpenFloor(x, z, 2) || Math.Abs(next.Surface - here.Surface) > 1
                    || Math.Min(next.Roof, here.Roof) - Math.Max(next.Surface, here.Surface) < 2) continue;
                seen.Add((x, z));
                queue.Enqueue((x, z));
            }
        }
        return seen;
    }

    private static bool IsReached(HashSet<(int, int)> reached, int x, int z)
    {
        for (var dx = -6; dx <= 6; dx++)
        for (var dz = -6; dz <= 6; dz++)
            if (reached.Contains((x + dx, z + dz))) return true;
        return false;
    }

    [Fact]
    public void NoFluidOfAGeneratedHallStandsOpenToAirItWouldRunInto()
    {
        var at = Open(1337);
        const int half = 3;
        var chunks = new Dictionary<(int, int, int), Chunk>();
        int cx = at.X >> Chunk.SizeShift, cz = at.Z >> Chunk.SizeShift;
        ushort Block(int x, int y, int z, out byte state)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!chunks.TryGetValue(key, out var chunk))
            {
                chunk = new Chunk(null!, new System.Numerics.Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk, null, true);
                chunks[key] = chunk;
            }
            state = chunk.GetLocalState(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
            return chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
        }

        var fluids = 0;
        for (var x = (cx - half) << Chunk.SizeShift; x < (cx + half) << Chunk.SizeShift; x++)
        for (var z = (cz - half) << Chunk.SizeShift; z < (cz + half) << Chunk.SizeShift; z++)
        {
            var column = UnderJungleLand.ColumnAt(x, z);
            if (!column.IsOpen) continue;
            for (var y = column.Floor - 1; y <= column.Roof + 1; y++)
            {
                if (!BlockType.IsFluid(Block(x, y, z, out var state))) continue;
                fluids++;
                var below = Block(x, y - 1, z, out _);
                Assert.False(IsOpen(below), $"a fluid over a hole at ({x}, {y}, {z})");
                // Falling water, and the thin lip it goes over, runs on down and never sideways
                if (state != 0 && BlockType.IsFluid(below)) continue;
                foreach (var (dx, dz) in Sides)
                    Assert.False(IsOpen(Block(x + dx, y, z + dz, out _)), $"a fluid open to its side at ({x}, {y}, {z})");
            }
        }
        Assert.True(fluids > 0, "the sample holds no water");
    }

    private static bool IsOpen(ushort id) => !BlockType.IsSolid(id) && !BlockType.IsFluid(id);
}
