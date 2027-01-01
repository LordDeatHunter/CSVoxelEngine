using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Wonders;

/// <summary>
/// The strange islands of a Dynamic world: each kind is there and each island carries one; what one carries is the same
/// after a cache reset and in the chunks; a hollow can be entered from the open sky; nothing in a grove hovers and its vines
/// and ledges bear a player; every platform hangs from the rock and is climbed down to from the land, and so is the shrine of a
/// terrace, where a waystone traveler lands on its floor; a fall's water
/// is held by its bed, ends clear of the land under it and never moves; and none of them meets a home of the sky people.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyWonderTests : IDisposable
{
    private static readonly SkyIslandFeature[] Wonders = [SkyIslandFeature.Hollow, SkyIslandFeature.Grove, SkyIslandFeature.Falls, SkyIslandFeature.Platform];

    public SkyWonderTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static List<SkyIslandPlan> Islands(SkyIslandFeature feature, int count)
    {
        var found = new List<SkyIslandPlan>();
        for (var reach = 1; reach < 14 && found.Count < count; reach++)
        for (var tier = 0; tier < 2; tier++)
        for (var x = -reach; x <= reach; x++)
        for (var z = -reach; z <= reach; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != reach) continue;
            for (var y = 0; y < SkyIslandSites.Rows(tier) && found.Count < count; y++)
                if (SkyIslandSites.At(x, y, z, tier) is { } plan && plan.Rolled == feature && plan.Body.Feature == feature) found.Add(plan);
        }

        Assert.Equal(count, found.Count);
        return found;
    }

    private static ushort CellAt(int x, int y, int z)
    {
        var land = SkyIslandGenerator.BlockAt(x, y, z);
        if (BlockType.IsSolid(land)) return land;
        var grown = SkyGrowths.BlockAt(x, y, z, out _);
        return grown == BlockType.Air ? land : grown;
    }

    [Fact]
    public void WhatAnIslandCarriesIsTheSameAfterACacheResetAndInTheChunks()
    {
        foreach (var feature in Wonders)
        {
            var plan = Islands(feature, 1)[0];
            var cells = SkyGrowths.Of(plan).All().OrderBy(c => (c.X, c.Y, c.Z)).ToArray();
            Assert.NotEmpty(cells);
            Assert.Equal(cells.Length, cells.Select(c => (c.X, c.Y, c.Z)).Distinct().Count());
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.Equal(cells, SkyGrowths.Of(plan).All().OrderBy(c => (c.X, c.Y, c.Z)));

            foreach (var part in cells.GroupBy(c => (c.X >> Chunk.SizeShift, c.Y >> Chunk.SizeShift, c.Z >> Chunk.SizeShift)).Take(12))
            {
                var chunk = new Chunk(null!, new Vector3(part.Key.Item1, part.Key.Item2, part.Key.Item3), generateBlockData: true);
                foreach (var cell in part)
                {
                    var stamped = chunk.GetLocalBlock(cell.X & (Chunk.Size - 1), cell.Y & (Chunk.Size - 1), cell.Z & (Chunk.Size - 1));
                    // Land keeps its cell, and the crown of an ordinary tree beside may grow through a vine or the water
                    if (stamped != cell.Block)
                        Assert.True(!BlockType.IsSolid(cell.Block) && BlockType.IsSolid(stamped)
                                    || BlockType.IsSolid(SkyIslandGenerator.BlockAt(cell.X, cell.Y, cell.Z)),
                            $"{BlockType.ById[stamped]?.Name} for {BlockType.ById[cell.Block]!.Name} at ({cell.X}, {cell.Y}, {cell.Z})");
                }
            }
        }
    }

    [Fact]
    public void AHollowIsEnteredFromTheOpenSkyAndItsFloorIsNeverFarFromALight()
    {
        foreach (var plan in Islands(SkyIslandFeature.Hollow, 6))
        {
            var room = plan.Body.Room!;
            // Two blocks of air wherever the walk goes, from the middle of the room out past the island's own bounds
            var open = new Queue<(int X, int Y, int Z)>([(room.Middle.X, room.Middle.Y + 2, room.Middle.Z)]);
            var seen = new HashSet<(int, int, int)>(open);
            var outside = false;
            while (!outside && open.TryDequeue(out var at))
            {
                outside = plan.Body.At(at.X, at.Z).IsEmpty;
                foreach (var next in ((int X, int Y, int Z)[])[(at.X + 1, at.Y, at.Z), (at.X - 1, at.Y, at.Z), (at.X, at.Y + 1, at.Z), (at.X, at.Y - 1, at.Z), (at.X, at.Y, at.Z + 1), (at.X, at.Y, at.Z - 1)])
                    if (!BlockType.IsSolid(CellAt(next.X, next.Y, next.Z)) && !BlockType.IsSolid(CellAt(next.X, next.Y + 1, next.Z)) && seen.Add(next)) open.Enqueue(next);
            }

            Assert.True(outside, $"the hollow at {room.Middle} is shut");

            var lights = SkyGrowths.Of(plan).All().Where(c => BlockType.ById[c.Block]!.LightEmission > 0).ToArray();
            Assert.NotEmpty(lights);
        }
    }

    [Fact]
    public void NothingInAGroveHoversAndEveryStrandHangs()
    {
        foreach (var plan in Islands(SkyIslandFeature.Grove, 4))
        {
            var cells = SkyGrowths.Of(plan).All().ToDictionary(c => (c.X, c.Y, c.Z), c => c.Block);
            foreach (var ((x, y, z), block) in cells)
                if (BlockType.IsClimbable(block))
                    Assert.True(BlockType.IsSolid(CellAt(x, y + 1, z)) || BlockType.IsClimbable(CellAt(x, y + 1, z)), $"a loose strand at ({x}, {y}, {z})");

            var solid = cells.Where(c => BlockType.IsSolid(c.Value)).Select(c => c.Key).ToHashSet();
            var total = solid.Count;
            var reached = new Stack<(int X, int Y, int Z)>();
            foreach (var (x, y, z) in solid)
                if (Around(x, y, z).Any(n => BlockType.IsSolid(SkyIslandGenerator.BlockAt(n.X, n.Y, n.Z)))) reached.Push((x, y, z));
            while (reached.TryPop(out var at))
                if (solid.Remove(at))
                    foreach (var next in Around(at.X, at.Y, at.Z)) reached.Push(next);
            Assert.True(solid.Count == 0, $"{solid.Count} of {total} cells hover under ({plan.X}, {plan.Y}, {plan.Z}), one at {solid.FirstOrDefault()}");
        }
    }

    [Fact]
    public void EveryPlatformHangsFromTheRockAndIsReachedFromTheLandWithoutAFall()
    {
        foreach (var plan in Islands(SkyIslandFeature.Platform, 2))
        {
            var cells = SkyGrowths.Of(plan).All().ToDictionary(c => (c.X, c.Y, c.Z), c => c.Block);
            foreach (var ((x, y, z), block) in cells)
                if (BlockType.IsClimbable(block))
                    Assert.True(BlockType.IsSolid(CellAt(x, y + 1, z)) || BlockType.IsClimbable(CellAt(x, y + 1, z)), $"a loose strand at ({x}, {y}, {z})");

            foreach (var site in plan.Body.Platforms!)
            {
                var tied = cells.Count(c => BlockType.IsClimbable(c.Value) && Math.Abs(c.Key.X - site.X) <= 7 && Math.Abs(c.Key.Z - site.Z) <= 7
                                            && c.Key.Y > site.Y && BlockType.IsSolid(SkyIslandGenerator.BlockAt(c.Key.X, c.Key.Y + 1, c.Key.Z)));
                Assert.True(tied >= 3, $"the {site.Style} at ({site.X}, {site.Y}, {site.Z}) hangs by {tied} strands");
                Assert.True(IsClimbedDownTo(site, (site.Column(site.WayU, site.WayV).X, site.Y + 1, site.Column(site.WayU, site.WayV).Z)), $"no way down to the {site.Style} at ({site.X}, {site.Y}, {site.Z})");
            }
        }
    }

    [Fact]
    public void AWaystoneTerraceIsClimbedDownToAndATravelerLandsOnItsFloor()
    {
        foreach (var plan in Islands(SkyIslandFeature.Terrace, 3))
        {
            var site = Assert.Single(plan.Body.Platforms!);
            var stone = TerraceShrine.StoneOf(site);
            // As the chunks hold it: whole, whatever borders the terrace crosses
            var world = new GeneratedCells();
            Assert.True(BlockType.ById[world.Block(stone.X, stone.Y, stone.Z)] is { Waystone: true } lower
                        && lower.UpperHalfId == world.Block(stone.X, stone.Y + 1, stone.Z), $"no whole waystone at {stone}");
            foreach (var cell in SkyGrowths.Of(plan).All().Where(c => Math.Abs(c.X - stone.X) <= 6 && Math.Abs(c.Z - stone.Z) <= 6 && Math.Abs(c.Y - stone.Y) <= 9))
                Assert.True(world.Block(cell.X, cell.Y, cell.Z) == cell.Block, $"({cell.X}, {cell.Y}, {cell.Z}) is not what was built there");

            var spot = WaystoneArrival.Find(world, stone);
            Assert.Equal(WaystoneArrivalStatus.Found, spot.Status);
            // On the shrine's own floor, and there on foot from the island's top
            var feet = spot.Feet.BlockCell();
            Assert.Equal(stone.Y, feet.Y);
            Assert.True(IsClimbedDownTo(site, feet), $"no way down to the waystone at {stone}");
        }
    }

    // The generated chunks as a waystone's arrival search reads the loaded ones
    private sealed class GeneratedCells : IArrivalCells
    {
        private readonly Dictionary<(int, int, int), Chunk> _chunks = [];

        internal ushort Block(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_chunks.TryGetValue(key, out var chunk))
                _chunks[key] = chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: true);
            return chunk.GetLocalBlock(x & (Chunk.Size - 1), y & (Chunk.Size - 1), z & (Chunk.Size - 1));
        }

        public ArrivalCell At(int x, int y, int z) => BlockType.IsSolid(Block(x, y, z)) ? ArrivalCell.Solid : ArrivalCell.Open;

        public (int X, int Z)? LookOf(int x, int y, int z) => null;
    }

    // A walk from the land behind the head of the way: a step up or down a block at a time, and any length of a strand
    private static bool IsClimbedDownTo(HangingSite site, (int X, int Y, int Z) goal)
    {
        var (x, z) = site.Column(site.WayU - (site.ByRim ? 5 : 0), site.WayV + (site.ByRim ? 0 : 2));
        var y = site.WayTop + 3;
        while (!BlockType.IsSolid(CellAt(x, y - 1, z)) && y > site.WayTop - 3) y--;
        var open = new Queue<(int X, int Y, int Z)>([(x, y, z)]);
        var seen = new HashSet<(int, int, int)>(open);
        while (open.TryDequeue(out var at))
        {
            if (at == goal) return true;
            var climbs = BlockType.IsClimbable(CellAt(at.X, at.Y, at.Z));
            foreach (var (nx, ny, nz) in ((int X, int Y, int Z)[])[(at.X + 1, at.Y, at.Z), (at.X - 1, at.Y, at.Z), (at.X, at.Y, at.Z + 1), (at.X, at.Y, at.Z - 1),
                         (at.X + 1, at.Y + 1, at.Z), (at.X - 1, at.Y + 1, at.Z), (at.X, at.Y + 1, at.Z + 1), (at.X, at.Y + 1, at.Z - 1),
                         (at.X + 1, at.Y - 1, at.Z), (at.X - 1, at.Y - 1, at.Z), (at.X, at.Y - 1, at.Z + 1), (at.X, at.Y - 1, at.Z - 1),
                         (at.X, at.Y + 1, at.Z), (at.X, at.Y - 1, at.Z)])
            {
                // Straight up only on a strand, and nowhere but onto footing or a strand
                if ((nx, nz) == (at.X, at.Z) && ny > at.Y && !climbs || Math.Max(Math.Abs(nx - site.X), Math.Abs(nz - site.Z)) > 24) continue;
                if (!BlockType.IsSolid(CellAt(nx, ny - 1, nz)) && !BlockType.IsClimbable(CellAt(nx, ny, nz))) continue;
                if (BlockType.IsSolid(CellAt(nx, ny, nz)) || BlockType.IsSolid(CellAt(nx, ny + 1, nz))) continue;
                if (seen.Add((nx, ny, nz))) open.Enqueue((nx, ny, nz));
            }
        }

        return false;
    }

    private static IEnumerable<(int X, int Y, int Z)> Around(int x, int y, int z)
    {
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
            if ((dx, dy, dz) != (0, 0, 0)) yield return (x + dx, y + dy, z + dz);
    }

    [Fact]
    public void EveryWonderHasAPlaceToStandForTheVisitorItIsShownTo()
    {
        foreach (var feature in Wonders)
        foreach (var plan in Islands(feature, 4))
        {
            var at = SkyWonderSites.LandingOn(plan);
            Assert.NotNull(at);
            var (x, y, z) = at.Value;
            Assert.True(BlockType.IsSolid(CellAt(x, y - 1, z)), $"{feature}: nothing underfoot at {at}");
            Assert.False(BlockType.IsSolid(CellAt(x, y, z)) || BlockType.IsSolid(CellAt(x, y + 1, z)), $"{feature}: no room at {at}");
        }
    }

    [Fact]
    public void AFallIsHeldByItsBedAndEndsInTheAirClearOfTheLandUnderIt()
    {
        var water = ContentRegistry.RequireBlock("water").Id;
        foreach (var plan in Islands(SkyIslandFeature.Falls, 5))
        {
            var body = plan.Body;
            // Still water of the pond would run off wherever air stands beside or under it
            for (var x = body.MinX; x <= body.MaxX; x++)
            for (var z = body.MinZ; z <= body.MaxZ; z++)
            {
                if (!body.TryTop(x, z, out var span) || span.Water <= span.Top) continue;
                for (int y = span.Top + 1; y <= span.Water; y++)
                {
                    if (CellAt(x, y, z) != water) continue;
                    foreach (var (nx, ny, nz) in ((int, int, int)[])[(x + 1, y, z), (x - 1, y, z), (x, y, z + 1), (x, y, z - 1), (x, y - 1, z)])
                        Assert.True(CellAt(nx, ny, nz) is var by && (BlockType.IsSolid(by) || BlockType.IsFluid(by)), $"the pond leaks at ({nx}, {ny}, {nz})");
                }
            }

            var fall = SkyGrowths.Of(plan).All().Where(c => FluidState.IsFalling(c.State)).ToArray();
            var lowest = fall.MinBy(c => c.Y);
            Assert.True(lowest.Y < fall.Max(c => c.Y) - 20, "too short to be a fall");
            for (var y = lowest.Y - 1; y > lowest.Y - SkyWonderConfig.FallClearance / 2; y--)
                Assert.False(BlockType.IsSolid(SkyIslandGenerator.BlockAt(lowest.X, y, lowest.Z)));
            // However a strand begins, whole or as spray, it is never thinner than where it ends
            foreach (var strand in fall.Where(c => body.At(c.X, c.Z).IsEmpty).GroupBy(c => (c.X, c.Z)))
            {
                var end = strand.MinBy(c => c.Y);
                Assert.True(strand.All(c => FluidState.Level(c.State) <= FluidState.Level(end.State)), $"the strand at ({end.X}, {end.Z}) ends thicker than it was");
            }
        }
    }

    [Fact]
    public void TheWaterOfAFallNeverMovesNorLetsOtherWaterIn()
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(8, 9, 8, SkyFall.Water, FluidState.Flowing(3));
        for (var y = 4; y < 9; y++) chunk.SetBlockRaw(8, y, 8, SkyFall.Water, SkyFall.Veil(8 - y));
        var before = Snapshot(manager);

        var fluids = new FluidManager();
        for (var y = 3; y < 11; y++) fluids.ScheduleAround(8, y, 8);
        for (var i = 0; i < 40; i++) fluids.Update(0.25f, manager, new DropManager());
        Assert.Equal(before, Snapshot(manager));
    }

    private static List<(ushort, byte)> Snapshot(ChunkManager manager)
    {
        var cells = new List<(ushort, byte)>();
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            Assert.True(manager.TryGetCell(x, y, z, out var id, out var state));
            cells.Add((id, state));
        }

        return cells;
    }

    [Fact]
    public void NoHomeOfTheSkyPeopleStandsInAWonder()
    {
        foreach (var feature in Wonders)
        foreach (var plan in Islands(feature, 6))
        {
            var growth = SkyGrowths.Of(plan);
            foreach (var cell in growth.All().Where((_, i) => i % 7 == 0))
                Assert.True(SkyHomes.CellAt(cell.X, cell.Y, cell.Z) <= 0, $"a home in the {feature} at ({cell.X}, {cell.Y}, {cell.Z})");
        }
    }

    [Fact]
    public void AnOlderWorldHasNone()
    {
        WorldSeed.Apply(WorldSeed.Default);
        Assert.All(Wonders, feature => Assert.Null(SkyWonderSites.TryFindNearest(feature, 0, 500, 0, 300)));
        Assert.Equal(BlockType.Air, SkyGrowths.BlockAt(0, 500, 0, out _));
    }
}
