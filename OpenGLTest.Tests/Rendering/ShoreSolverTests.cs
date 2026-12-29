using System;
using VoxelEngine.Effects.Water.Shores;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

/// <summary>What the shore field says of a body of water, whichever tile it is asked from.</summary>
public class ShoreSolverTests
{
    // Solves the tile whose corner is at (x0, z0) of a world where `isWater` says which columns are still water at row 0
    private static ShoreColumn[] Solve(Func<int, int, bool> isWater, ShoreGround land, int x0 = 0, int z0 = 0) =>
        Solved(isWater, land, x0, z0).Columns;

    private static ShoreSolver Solved(Func<int, int, bool> isWater, ShoreGround land, int x0 = 0, int z0 = 0)
    {
        var solver = new ShoreSolver();
        for (var x = -ShoreSolver.Halo; x < ShoreSolver.Tile + ShoreSolver.Halo; x++)
        for (var z = -ShoreSolver.Halo; z < ShoreSolver.Tile + ShoreSolver.Halo; z++)
            solver.Level[ShoreSolver.IndexOf(x, z)] = isWater(x0 + x, z0 + z) ? 0 : ShoreSolver.NoLevel;
        solver.Solve((_, _, _) => land);
        return solver;
    }

    [Fact]
    public void OnlyALargerBodyHasWaves()
    {
        Assert.DoesNotContain(Solve((x, z) => x is >= 4 and < 11 && z is >= 4 and < 11, ShoreGround.Level), c => c.Strength > 0f);
        // A channel is long but never wide
        Assert.DoesNotContain(Solve((x, _) => x is >= 4 and < 9, ShoreGround.Level), c => c.Strength > 0f);
        Assert.Contains(Solve((x, _) => x >= 8, ShoreGround.Level), c => c is { Strength: 1f, Washed: true });
    }

    [Fact]
    public void AWaveWashesOverLevelLandAndUpWalls()
    {
        var cliff = Solved((x, _) => x >= 8, ShoreGround.Wall);
        Assert.Contains(cliff.Columns, c => c.Strength > 0f);
        Assert.DoesNotContain(cliff.Columns, c => c.Washed || c.Spill > 0f);
        Assert.NotEmpty(cliff.Walls);
        Assert.Empty(Solved((x, _) => x >= 8, ShoreGround.Level).Walls);
    }

    [Fact]
    public void TilesAgreeOnEveryColumn()
    {
        // A ragged coast with a cove and an islet, solved from tiles that overlap
        static bool IsWater(int x, int z) => x + 5f * MathF.Sin(z * 0.4f) > 6f && (x - 14) * (x - 14) + (z - 5) * (z - 5) > 6;
        var tile = Solve(IsWater, ShoreGround.Level);
        foreach (var (dx, dz) in new[] { (5, 0), (-7, 3), (0, 9), (11, -12) })
        {
            var other = Solve(IsWater, ShoreGround.Level, dx, dz);
            for (var x = Math.Max(0, dx); x < Math.Min(ShoreSolver.Tile, ShoreSolver.Tile + dx); x++)
            for (var z = Math.Max(0, dz); z < Math.Min(ShoreSolver.Tile, ShoreSolver.Tile + dz); z++)
                Assert.Equal(tile[x * ShoreSolver.Tile + z], other[(x - dx) * ShoreSolver.Tile + z - dz]);
        }
    }
}
