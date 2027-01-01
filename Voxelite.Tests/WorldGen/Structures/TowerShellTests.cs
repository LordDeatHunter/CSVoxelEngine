using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>The battle tower's shell geometry (<see cref="TowerShell"/>) over the smallest, a middle and the largest
/// radius, the fewest and the most floors and every quarter turn.</summary>
public sealed class TowerShellTests
{
    private const int StepsPerTurn = WorldGenerationConfig.TowerStairStepsPerTurn;
    private const int Headroom = WorldGenerationConfig.TowerStairHeadroom;

    public TowerShellTests() => TestContent.EnsureLoaded();

    public static IEnumerable<object[]> Shapes()
    {
        int[] radii = [WorldGenerationConfig.TowerMinRadius, (WorldGenerationConfig.TowerMinRadius + WorldGenerationConfig.TowerMaxRadius) / 2,
            WorldGenerationConfig.TowerMaxRadius];
        int[] floors = [WorldGenerationConfig.TowerMinFloors, WorldGenerationConfig.TowerMaxFloors];
        foreach (var radius in radii)
        foreach (var floor in floors)
        for (var turns = 0; turns < 4; turns++)
            yield return [radius, floor, turns];
    }

    /// <summary>The headroom cell expected over half-step <paramref name="t"/>: the closed door on a door step, else air.</summary>
    private static int HeadroomOf(TowerSite s, int t) => TowerShell.IsDoorStep(s, t) ? TowerPalette.DoorBlock : BlockType.Air;

    /// <summary>Every column of the site's footprint box with its strip and ring.</summary>
    private static IEnumerable<(int Dx, int Dz, int Step, TowerRing Ring)> Columns(TowerSite s)
    {
        var r = s.OuterRadius;
        for (var dz = -r; dz <= r; dz++)
        for (var dx = -r; dx <= r; dx++)
        {
            var step = TowerShell.StepOf(s, dx, dz);
            yield return (dx, dz, step, TowerShell.RingOf(s, dx, dz, step));
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheStairClimbsHalfABlockAtATimeFromTheGroundToTheRoof(int radius, int floors, int turns)
    {
        var s = TowerSiteFixture.SiteOf(radius, floors, turns);
        var corridor = Columns(s).Where(c => c.Ring == TowerRing.Corridor).ToList();
        for (var t = 0; t < s.StairSteps; t++)
        {
            var stepY = TowerShell.StepY(s, t);
            var block = TowerShell.IsSlabStep(t) ? s.Palette.Step : s.Palette.Brick;
            var strip = t % StepsPerTurn;
            var walkable = corridor.Any(c => c.Step == strip
                                             && StructureCell.BlockOf(TowerShell.CellAt(s, c.Ring, c.Step, stepY)) == block
                                             && Enumerable.Range(stepY + 1, Headroom)
                                                 .All(y => TowerShell.CellAt(s, c.Ring, c.Step, y) == HeadroomOf(s, t)));
            Assert.True(walkable, $"half-step {t} has no corridor column with its step and headroom (r {radius}, {floors} floors, turn {turns})");
            if (t + 1 < s.StairSteps) Assert.InRange(TowerShell.StepY(s, t + 1) - stepY, 0, 1);
        }
        Assert.Equal(s.GroundY + 1, TowerShell.StepY(s, 0));
        Assert.Equal(s.RoofY, TowerShell.StepY(s, s.StairSteps - 1));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void ClosedDoorsSealEveryFloorEvenWithBreakableCellsRemoved(int radius, int floors, int turns)
    {
        var s = TowerSiteFixture.SiteOf(radius, floors, turns);
        var box = SiteBox.Round(s);

        // Solid: an unbreakable shell cell or a closed door. Breakable cells (slabs, the stoop), air, the dressing (ignored, it
        // is breakable), the dome (not shell) and everything the shell leaves alone are passable
        var solid = new bool[box.Length];
        for (var z = box.Z0; z < box.Z0 + box.Sz; z++)
        for (var x = box.X0; x < box.X0 + box.Sx; x++)
        {
            var dx = x - s.CenterX;
            var dz = z - s.CenterZ;
            var step = TowerShell.StepOf(s, dx, dz);
            var ring = TowerShell.RingOf(s, dx, dz, step);
            for (var y = box.Y0; y < box.Y0 + box.Sy; y++)
            {
                var cell = TowerShell.CellAt(s, ring, step, y);
                solid[box.Index(x, y, z)] = cell > 0 && BlockType.IsUnbreakable(StructureCell.BlockOf(cell));
            }
        }
        for (var k = 0; k < floors; k++)
            foreach (var (x, y, z) in s.DoorCells(k))
                solid[box.Index(x, y, z)] = true;

        var labels = Label(solid, box.Sx, box.Sy, box.Sz);
        var outside = labels[box.Index(box.X0, box.Y0, box.Z0)];
        Assert.True(outside > 0);
        var roofTop = labels[box.Index(s.CenterX, s.RoofY + 1, s.CenterZ)];
        var rooms = new int[floors];
        for (var k = 0; k < floors; k++)
        {
            rooms[k] = labels[box.Index(s.CenterX, s.FloorY(k) + 1, s.CenterZ)];
            Assert.True(rooms[k] > 0, $"room {k}'s sample cell is solid");
        }
        Assert.Equal(outside, rooms[0]);
        Assert.Equal(floors, rooms.Distinct().Count());
        for (var k = 1; k < floors; k++)
        {
            Assert.NotEqual(outside, rooms[k]);
            Assert.NotEqual(roofTop, rooms[k]);
        }
    }

    // The site's footprint box from its foundation to its top, one cell of air wider on every side, and a cell's index in it
    private readonly record struct SiteBox(int X0, int Y0, int Z0, int Sx, int Sy, int Sz)
    {
        public static SiteBox Round(TowerSite s) =>
            new(s.MinX - 1, s.BottomY - 1, s.MinZ - 1, s.MaxX - s.MinX + 3, s.TopY - s.BottomY + 3, s.MaxZ - s.MinZ + 3);

        public int Length => Sx * Sy * Sz;

        public int Index(int x, int y, int z) => ((y - Y0) * Sz + (z - Z0)) * Sx + (x - X0);
    }

    // Face-connected component labels of the passable cells (0 = solid)
    private static int[] Label(bool[] solid, int sx, int sy, int sz)
    {
        var labels = new int[solid.Length];
        var queue = new Queue<int>();
        var next = 0;
        var layer = sx * sz;
        for (var start = 0; start < solid.Length; start++)
        {
            if (solid[start] || labels[start] != 0) continue;
            labels[start] = ++next;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                var x = i % sx;
                var z = i / sx % sz;
                var y = i / layer;
                if (x > 0) Visit(i - 1);
                if (x < sx - 1) Visit(i + 1);
                if (z > 0) Visit(i - sx);
                if (z < sz - 1) Visit(i + sx);
                if (y > 0) Visit(i - layer);
                if (y < sy - 1) Visit(i + layer);
            }
        }
        return labels;

        void Visit(int j)
        {
            if (solid[j] || labels[j] != 0) return;
            labels[j] = next;
            queue.Enqueue(j);
        }
    }
}
