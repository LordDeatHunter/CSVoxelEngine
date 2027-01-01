using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.RiverCountry;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.RiverCountry;

/// <summary>The one rule of the jungle's river country (<see cref="JungleRivers"/>): its water is held in.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleRiversTests : IDisposable
{
    // Chunk columns with a river of the country looked at per seed, and how far out they are searched
    private const int Columns = 60;
    private const int SearchSteps = 4000;

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Theory]
    [InlineData(1337)]
    [InlineData(42)]
    [InlineData(7)]
    public void NoBankStandsUnderTheRiverItHolds(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        int found = 0, wet = 0;
        for (var i = 1; i < SearchSteps && found < Columns; i++)
        {
            // A widening spiral, one probe about every 90 blocks
            var turn = MathF.Sqrt(i) * 3.5f;
            var radius = MathF.Sqrt(i) * 180f;
            int x = (int)(MathF.Cos(turn) * radius), z = (int)(MathF.Sin(turn) * radius);
            if (JungleRivers.Opening(x, z) <= 0f || WaterBodies.RiverWeight(x, z) <= 0f) continue;
            found++;
            wet += AssertHeld(x >> Chunk.SizeShift << Chunk.SizeShift, z >> Chunk.SizeShift << Chunk.SizeShift);
        }
        Assert.True(wet > 0, "no river country water was found to look at");
    }

    // Every wet column's dry neighbors reach its water level; the wet columns counted
    private static int AssertHeld(int x0, int z0)
    {
        var wet = 0;
        for (var x = x0; x < x0 + Chunk.Size; x++)
        for (var z = z0; z < z0 + Chunk.Size; z++)
        {
            var (height, level) = At(x, z);
            if (height >= level) continue;
            wet++;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var (beside, water) = At(x + dx, z + dz);
                Assert.True(beside >= level || beside < water,
                    $"the water at ({x},{z}) stands at {level} beside dry land at {beside}");
            }
        }
        return wet;
    }

    private static (int Height, int Level) At(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.WaterLevel[i]);
    }
}
