using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Anomalies;

/// <summary>
/// The anomaly sinkholes' material and floor (<see cref="SinkholeCut"/>, <see cref="SinkholeStone"/>): a desert pit's
/// rim, ledge, walls and floor hold no plain stone and no loose pocket under the soil and its exposed tops are
/// sandstone, a pit elsewhere keeps its plain stone, every pit's floor is uneven but never under its lowest level, and
/// the stamped cells are a function of the position alone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SinkholeTests : IDisposable
{
    private const int Seed = 1337;

    private readonly ushort _stone;
    private readonly ushort _sandstone;
    private readonly ushort _rockSalt;

    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;
    private readonly Dictionary<(int, int, int), Chunk> _chunks = new();

    public SinkholeTests()
    {
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        _stone = ContentRegistry.RequireBlock("stone").Id;
        _sandstone = ContentRegistry.RequireBlock("sandstone").Id;
        _rockSalt = ContentRegistry.RequireBlock("rock_salt").Id;
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void ADesertPitIsSandstoneThrough()
    {
        var hole = FindSinkhole(desert: true);
        var shaftTops = 0;
        var foreign = new List<string>();
        foreach (var (x, z) in ShellColumns(hole))
        {
            var top = Top(x, z);
            var soilBottom = top - Soil(x, z);
            for (var y = hole.ShellBottom; y <= top; y++)
            {
                var cell = Block(x, y, z);
                Assert.True(cell != _stone, $"plain stone at ({x}, {y}, {z}) in the desert pit at ({hole.CenterX}, {hole.CenterZ})");
                // Nothing loose under the soil, where a pocket would hang over the shaft
                if (y <= soilBottom && BlockType.IsFalling(cell))
                    Assert.Fail($"loose {BlockType.ById[cell]!.Name} at ({x}, {y}, {z}) in the desert pit at ({hole.CenterX}, {hole.CenterZ})");
            }
            var height = int.MaxValue;
            if (hole.Apply(x, z, ref height) != 2) continue;
            shaftTops++;
            // Its floor and ledge tops are the desert's rock, broken only by an ore or a rock salt patch on the bare rock
            var block = Block(x, top, z);
            if (block != _sandstone && block != _rockSalt && !BlockType.ById[block]!.Name.EndsWith("_ore"))
                foreign.Add($"{BlockType.ById[block]!.Name} at ({x}, {top}, {z})");
        }
        Assert.True(shaftTops > 0);
        Assert.True(foreign.Count == 0, $"the desert pit's tops wear {string.Join(", ", foreign)}");
    }

    [Fact]
    public void APitElsewhereKeepsItsPlainStone()
    {
        // Only the desert's pits turn to sandstone: elsewhere the deep wall under the shallow cover stays plain stone
        var hole = FindSinkhole(desert: false);
        var stone = 0;
        foreach (var (x, z) in ShellColumns(hole))
            for (var y = hole.ShellBottom; y <= Top(x, z); y++)
                if (Block(x, y, z) == _stone) stone++;
        Assert.True(stone > 0, $"no plain stone left round the pit at ({hole.CenterX}, {hole.CenterZ})");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePitFloorIsUnevenButNeverUnderItsLowestLevel(bool desert)
    {
        var hole = FindSinkhole(desert);
        var floorHeights = new HashSet<int>();
        var cx = (int)MathF.Floor(hole.CenterX);
        var cz = (int)MathF.Floor(hole.CenterZ);
        var span = (int)hole.Radius;
        for (var x = cx - span; x <= cx + span; x++)
        for (var z = cz - span; z <= cz + span; z++)
        {
            var cut = int.MaxValue;
            if (hole.Apply(x, z, ref cut) != 2 || cut > hole.Floor + SinkholeCut.MaxFloorRise) continue;
            var top = Top(x, z);
            Assert.True(top >= Math.Max(hole.Floor, AnomalyConfig.SinkholeMinFloorY),
                $"the floor of the pit at ({hole.CenterX}, {hole.CenterZ}) sinks to {top} under its level {hole.Floor}");
            floorHeights.Add(top);
        }
        Assert.True(floorHeights.Count >= 3, $"the floor of the pit at ({hole.CenterX}, {hole.CenterZ}) is flat: {floorHeights.Count} levels");
    }

    [Fact]
    public void ThePitIsTheSameFromAFreshGeneration()
    {
        var hole = FindSinkhole(desert: true);
        var x = (int)MathF.Floor(hole.CenterX);
        var z = (int)MathF.Floor(hole.CenterZ);
        var y = Top(x, z);
        var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var first = ChunkAt(key);
        var again = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: true);
        for (var lx = 0; lx < Chunk.Size; lx++)
        for (var ly = 0; ly < Chunk.Size; ly++)
        for (var lz = 0; lz < Chunk.Size; lz++)
            Assert.Equal(first.GetLocalBlock(lx, ly, lz), again.GetLocalBlock(lx, ly, lz));
    }

    // The nearest sinkhole to the origin that is (or is not) a desert one
    private static SinkholeCut FindSinkhole(bool desert)
    {
        for (var r = 0; r < 26; r++)
        for (var gx = -r; gx <= r; gx++)
        for (var gz = -r; gz <= r; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != r) continue;
            if (AnomalySites.SiteAt(gx, gz)?.Sinkhole is { } hole && hole.Desert == desert) return hole;
        }
        Assert.Fail($"no {(desert ? "desert" : "non-desert")} sinkhole near the origin");
        return default;
    }

    private static IEnumerable<(int X, int Z)> ShellColumns(SinkholeCut hole)
    {
        var reach = (int)MathF.Ceiling(hole.Reach);
        var cx = (int)MathF.Floor(hole.CenterX);
        var cz = (int)MathF.Floor(hole.CenterZ);
        for (var x = cx - reach; x <= cx + reach; x++)
        for (var z = cz - reach; z <= cz + reach; z++)
            if (hole.InShell(x, z)) yield return (x, z);
    }

    private static int Top(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    private static int Soil(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return column.DirtDepth[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    private ushort Block(int x, int y, int z) =>
        ChunkAt((x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift))
            .GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);

    private Chunk ChunkAt((int X, int Y, int Z) key)
    {
        if (!_chunks.TryGetValue(key, out var chunk))
            _chunks[key] = chunk = new Chunk(null!, new Vector3(key.X, key.Y, key.Z), generateBlockData: true);
        return chunk;
    }
}
