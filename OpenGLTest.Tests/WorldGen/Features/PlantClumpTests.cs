using System.Collections.Generic;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>The clumped-plant rule (<see cref="PlantClumps"/> over a <see cref="PlantClumpSpec"/>), tested on the
/// pattern itself, before any terrain can reject a member.</summary>
public sealed class PlantClumpTests
{
    private const int SeedA = WorldSeed.Default;

    private static PlantClumpSpec SpecNamed(string name) => name switch
    {
        "cotton" => CottonGenerator.Clumps,
        "loose" => new PlantClumpSpec(cellShift: 4, radius: 5, jitter: 7, minMembers: 9, chance: 0.8f,
            edgeDensity: 0.3f, salt: 0x51A7),
        _ => new PlantClumpSpec(cellShift: 1, radius: 0, jitter: 0, minMembers: 1, chance: 0.5f,
            edgeDensity: 0f, salt: 0x51A8),
    };

    public PlantClumpTests() => TestContent.EnsureLoaded();

    /// <summary>Every accepted clump in a block of cells around the origin, with its center.</summary>
    private static List<(int CellX, int CellZ, int X, int Z)> Clumps(PlantClumpSpec spec, int seed, int cells = 24)
    {
        var found = new List<(int, int, int, int)>();
        for (var cx = -cells; cx < cells; cx++)
        for (var cz = -cells; cz < cells; cz++)
            if (PlantClumps.TryGetClump(spec, seed, cx, cz, out var x, out var z))
                found.Add((cx, cz, x, z));
        Assert.NotEmpty(found);
        return found;
    }

    [Fact]
    public void AClumpStraddlingACellBorderHasMembersOnBothSides()
    {
        // The loose spec reaches past its cell, so its far-side members exist only because a
        // column asks its neighboring cells as well
        var spec = SpecNamed("loose");
        var checkedClumps = 0;
        foreach (var (cellX, cellZ, cx, cz) in Clumps(spec, SeedA))
        {
            var own = 0;
            var across = 0;
            for (var dx = -spec.Radius; dx <= spec.Radius; dx++)
            for (var dz = -spec.Radius; dz <= spec.Radius; dz++)
            {
                var x = cx + dx;
                var z = cz + dz;
                if (!PlantClumps.IsMember(spec, SeedA, cx, cz, x, z)) continue;
                if ((x >> spec.CellShift, z >> spec.CellShift) == (cellX, cellZ)) own++;
                else
                {
                    across++;
                    // Asked from the neighboring cell's side, the column is still this clump's
                    // (the loose spec can overlap, so another clump may answer first; it must
                    // still answer)
                    Assert.True(PlantClumps.TryGetMember(spec, SeedA, x, z, null, out _, out _),
                        $"({x}, {z}) across the border of cell ({cellX}, {cellZ}) lost its clump");
                }
            }

            if (own > 0 && across > 0) checkedClumps++;
        }

        Assert.True(checkedClumps > 0, "expected a loose clump with members on both sides of its cell border");
    }
}
