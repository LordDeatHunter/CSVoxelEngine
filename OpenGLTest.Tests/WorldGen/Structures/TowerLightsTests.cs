using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>
/// The battle tower's own lights (<see cref="TowerLights"/>) over the smallest and the largest radius, the fewest and the most
/// floors and every quarter turn: every one is really written into a wall and shines into a room or the stair but never
/// outside, every room has them all round, a closed door has one on either side, and the block is as much a wall as the brick
/// it replaces, in every palette.
/// </summary>
public sealed class TowerLightsTests
{
    private const int StepsPerTurn = WorldGenerationConfig.TowerStairStepsPerTurn;

    public TowerLightsTests() => TestContent.EnsureLoaded();

    public static IEnumerable<object[]> Shapes()
    {
        foreach (var radius in new[] { WorldGenerationConfig.TowerMinRadius, WorldGenerationConfig.TowerMaxRadius })
        foreach (var floors in new[] { WorldGenerationConfig.TowerMinFloors, WorldGenerationConfig.TowerMaxFloors })
        for (var turns = 0; turns < 4; turns++)
            yield return [radius, floors, turns];
    }

    private static TowerRing RingAt(TowerSite s, int x, int z)
    {
        int dx = x - s.CenterX, dz = z - s.CenterZ;
        return TowerShell.RingOf(s, dx, dz, TowerShell.StepOf(s, dx, dz));
    }

    private static IEnumerable<(int X, int Y, int Z)> Sides((int X, int Y, int Z) c) =>
        [(c.X - 1, c.Y, c.Z), (c.X + 1, c.Y, c.Z), (c.X, c.Y, c.Z - 1), (c.X, c.Y, c.Z + 1)];

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryLightIsSetInAWallAndShinesInsideOnly(int radius, int floors, int turns)
    {
        var s = TowerSiteFixture.SiteOf(radius, floors, turns);
        Assert.NotEmpty(s.Lights);
        foreach (var light in s.Lights)
        {
            Assert.Equal(s.Palette.Light, TowerGenerator.CellAt(s, light.X, light.Y, light.Z));
            Assert.Contains(RingAt(s, light.X, light.Z), new[] { TowerRing.InnerWall, TowerRing.OuterWall });
            Assert.Contains(Sides(light), c => RingAt(s, c.X, c.Z) is TowerRing.Room or TowerRing.Corridor
                                               && !BlockType.IsSolid(StructureCell.BlockOf(TowerGenerator.CellAt(s, c.X, c.Y, c.Z))));
            Assert.DoesNotContain(Sides(light), c => RingAt(s, c.X, c.Z) is TowerRing.Outside or TowerRing.Apron);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryRoomIsLitFromAllRound(int radius, int floors, int turns)
    {
        var s = TowerSiteFixture.SiteOf(radius, floors, turns);
        for (var k = 0; k < floors; k++)
        {
            var room = s.Lights.Where(l => l.Y > s.FloorY(k) && l.Y < s.FloorY(k + 1) && RingAt(s, l.X, l.Z) == TowerRing.InnerWall)
                .ToList();
            var quarters = room.Select(l => (l.X > s.CenterX, l.Z > s.CenterZ)).Distinct().Count();
            Assert.True(quarters == 4, $"floor {k} is lit from {quarters} quarters");
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void AClosedDoorHasALightOnEitherSideOfIt(int radius, int floors, int turns)
    {
        var s = TowerSiteFixture.SiteOf(radius, floors, turns);
        var onStair = new HashSet<int>();
        foreach (var (x, y, z) in s.Lights)
        {
            if (RingAt(s, x, z) != TowerRing.OuterWall) continue;
            var strip = TowerShell.StepOf(s, x - s.CenterX, z - s.CenterZ);
            for (var t = strip; t < s.StairSteps; t += StepsPerTurn)
                if (y > TowerShell.StepY(s, t) && y <= TowerShell.StepY(s, t) + WorldGenerationConfig.TowerStairHeadroom) onStair.Add(t);
        }
        for (var k = 0; k < floors; k++)
        {
            var door = s.DoorStep(k);
            var from = k == 0 ? 0 : s.LandingStep(k);
            Assert.Contains(onStair, t => t >= from && t < door);
            Assert.Contains(onStair, t => t > door + 1 && t <= s.LandingStep(k + 1));
        }
    }

    [Fact]
    public void ATowersLightIsAWallThatGlowsAndLeavesTheSpawnRulesAlone()
    {
        foreach (var palette in TowerPalette.All)
        {
            Assert.True(BlockType.Emission[palette.Light] > 0);
            // Nobody stood it there, so it keeps no mob away as a player's torch does
            Assert.Equal(0, BlockType.ManMadeEmission[palette.Light]);
            Assert.True(BlockType.IsUnbreakable(palette.Light));
            Assert.True(BlockType.CoversSkyById[palette.Light]);
            Assert.False(BlockType.PassesLightById[palette.Light]);
        }
        Assert.Equal(TowerPalette.All.Count, TowerPalette.All.Select(p => p.Light).Distinct().Count());
    }
}
