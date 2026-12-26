using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Integer-only rules of the volcano dungeon: its shaft and stairs, the three halls, the stairwells, the
/// antechamber, the gate and the chamber's arena; no seed, registry or column is initialized. The sites are synthetic,
/// one per entrance side, with crater floors across the legal range.</summary>
public sealed class VolcanoDeepShapeTests(ITestOutputHelper output)
{
    private static readonly VolcanoSite SurfaceOnly = new(true, 0f, 0f, 100f, 40f, 130, 100f);
    private static readonly VolcanoSite[] Sites = BuildSites();

    // One site per entrance side, the lowest and the highest legal crater floors among them
    private static VolcanoSite[] BuildSites()
    {
        var lowest = (int)WorldGenerationConfig.VolcanoMinSummit - WorldGenerationConfig.VolcanoCraterDrop;
        var highest = (int)WorldGenerationConfig.VolcanoMaxSummit - WorldGenerationConfig.VolcanoCraterDrop - 1;
        var floors = new[] { lowest, highest, (lowest + highest) / 2, lowest + 9 };
        var sites = new List<VolcanoSite>();
        for (var axis = -40; sites.Count < 4; axis += 7)
        {
            var site = new VolcanoSite(true, axis + 0.25f, -axis + 0.75f, 300f, 40f, floors[sites.Count], 100f,
                new VolcanoDeep(true, axis, -axis));
            if (sites.All(s => VolcanoLayout.FacingOf(s) != VolcanoLayout.FacingOf(site))) sites.Add(site);
        }
        return sites.ToArray();
    }

    public static TheoryData<int> SiteIndexes => new() { 0, 1, 2, 3 };

    private static VolcanoCell At(VolcanoSite site, int x, int y, int z) =>
        VolcanoShape.Classify(site, x, y, z, VolcanoShape.CraterFloorAt(site, x, z));

    /// <summary>Whether a body can stand in or pass through a cell: owned air, or the open sky over the crater
    /// floor (unowned cells there are the cone's air).</summary>
    private static bool Open(VolcanoSite site, int x, int y, int z)
    {
        var cell = At(site, x, y, z);
        return cell == VolcanoCell.Air || (cell == VolcanoCell.None && y > VolcanoShape.CraterFloorAt(site, x, z));
    }

    // A full block a body stands on (a railing, a chest, a waystone and a lantern are not floors)
    private static bool Rock(VolcanoCell cell) => cell is VolcanoCell.Lining or VolcanoCell.Magma or VolcanoCell.Brick
        or VolcanoCell.Paving or VolcanoCell.Basalt or VolcanoCell.Obsidian or VolcanoCell.Ember or VolcanoCell.Cracked or VolcanoCell.Brazier;

    /// <summary>Whether a body can stand on surface <paramref name="surface2"/> (half blocks) of a column: a full block or
    /// a slab right under it and two open cells over it.</summary>
    private static bool Stands(VolcanoSite site, int x, int z, int surface2)
    {
        var feet = (surface2 + 1) >> 1;
        var under = At(site, x, feet - 1, z);
        var floored = (surface2 & 1) == 0 ? Rock(under) : under == VolcanoCell.Slab;
        return floored && Open(site, x, feet, z) && Open(site, x, feet + 1, z);
    }

    /// <summary>Every standing place a body reaches from the crater floor beside the hole walking one column at a time
    /// and rising or falling at most half a block per step (no jumps, no drops, no digging), with the steps it took to
    /// get there: (x, z, surface in half blocks). Walked once per site, since several tests read it.</summary>
    private static Dictionary<(int X, int Z, int S), int> BuildWalk(VolcanoSite site)
    {
        var start = (site.Deep.AxisX + WorldGenerationConfig.VolcanoThroatRadius - 3, site.Deep.AxisZ,
            2 * (VolcanoShaft.ThroatTop(site) + 1));
        Assert.True(Stands(site, start.Item1, start.Item2, start.Item3), "the crater floor is no floor");
        var seen = new Dictionary<(int X, int Z, int S), int> { [start] = 0 };
        var queue = new Queue<(int X, int Z, int S)>();
        queue.Enqueue(start);
        var reach = VolcanoShape.DeepReach;
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var nx = at.X + dx;
                var nz = at.Z + dz;
                if (Math.Abs(nx - site.Deep.AxisX) > reach || Math.Abs(nz - site.Deep.AxisZ) > reach) continue;
                for (var ns = at.S - 1; ns <= at.S + 1; ns++)
                {
                    if (seen.ContainsKey((nx, nz, ns)) || !Stands(site, nx, nz, ns)) continue;
                    seen[(nx, nz, ns)] = seen[at] + 1;
                    queue.Enqueue((nx, nz, ns));
                }
            }
        }
        return seen;
    }

    private static readonly Lazy<Dictionary<(int X, int Z, int S), int>>[] Walks =
        Sites.Select(site => new Lazy<Dictionary<(int X, int Z, int S), int>>(() => BuildWalk(site))).ToArray();

    // Whether a walk stands beside a cell at its feet's level
    private static bool Beside(Dictionary<(int X, int Z, int S), int> walk, int x, int y, int z) =>
        walk.Keys.Any(p => (p.S + 1) >> 1 == y && Math.Abs(p.X - x) + Math.Abs(p.Z - z) == 1);

    // The standing place on the arena's gallery where the gate's tunnel opens into the chamber
    private static (int X, int Z, int S) GateLanding(VolcanoSite site)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        const int along = WorldGenerationConfig.VolcanoChamberRadius - 2;
        return (site.Deep.AxisX + fx * along, site.Deep.AxisZ + fz * along, 2 * VolcanoArena.DeckLevel);
    }

    // The dungeon's cells as a waystone arrival reads them
    private sealed class GeneratedCells(VolcanoSite site) : IArrivalCells
    {
        public ArrivalCell At(int x, int y, int z)
        {
            var id = VolcanoStamp.OriginalAt(site, x, y, z).Block;
            if (BlockType.IsFluid(id)) return ArrivalCell.Blocked;
            return BlockType.IsSolid(id) ? ArrivalCell.Solid : ArrivalCell.Open;
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void ATravelerToEitherWaystoneArrivesOnTheDungeonsWalkBesideItFacingAway(int which)
    {
        var site = Sites[which];
        var walk = Walks[which].Value;
        foreach (var stone in VolcanoShaft.WaystoneCells(site))
        {
            var spot = WaystoneArrival.Find(new GeneratedCells(site), stone);
            Assert.Equal(WaystoneArrivalStatus.Found, spot.Status);
            Assert.NotNull(spot.Yaw);
            var (x, y, z) = (MathUtils.FloorToInt(spot.Feet.X), MathUtils.FloorToInt(spot.Feet.Y), MathUtils.FloorToInt(spot.Feet.Z));
            // On the stone's own floor, a step from it, on ground the way down walks over
            Assert.Equal(stone.Y, y);
            Assert.True(Math.Abs(x - stone.X) <= 2 && Math.Abs(z - stone.Z) <= 2);
            Assert.True(walk.ContainsKey((x, z, 2 * y)), $"the arrival at {x},{y},{z} is off the dungeon's walk");
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheWayDownWalksFromTheCraterToTheArenaPastEveryChestPostAndWaystoneInUnderNinetySeconds(int which)
    {
        var site = Sites[which];
        var walk = Walks[which].Value;
        Assert.Contains(walk.Keys, p => VolcanoArena.ZoneAt(site, p.X - site.Deep.AxisX, p.Z - site.Deep.AxisZ)
            == VolcanoArenaZone.Core);
        foreach (var (cx, cy, cz, _) in VolcanoRooms.Chests(site))
            Assert.True(Beside(walk, cx, cy, cz), $"the chest at {cx},{cy},{cz} is out of reach");
        var (ax, ay, az) = VolcanoArena.ChestCellOf(site);
        Assert.True(Beside(walk, ax, ay, az), "the arena's chest is out of reach");
        foreach (var (wx, wy, wz) in VolcanoShaft.WaystoneCells(site))
            Assert.True(Beside(walk, wx, wy, wz), $"the waystone at {wx},{wy},{wz} is out of reach");
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
            foreach (var (px, py, pz, _) in VolcanoRooms.Posts(site, floor))
                Assert.True(walk.ContainsKey((px, pz, 2 * py)), $"the post at {px},{py},{pz} is no reachable floor");

        // The plain walk to the arena's gate, at the player's walking speed
        var steps = walk[GateLanding(site)];
        var drop = VolcanoShaft.ThroatTop(site) + 1 - VolcanoLayout.GateLevel;
        output.WriteLine($"site {which}: {drop} blocks down, {steps} steps, {steps / PlayerPhysics.BaseSpeed:F0} s");
        Assert.True(steps / PlayerPhysics.BaseSpeed <= 90f, $"{steps} steps to the arena");
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheWayDownCrossesEveryHallAndBothStairwells(int which)
    {
        var site = Sites[which];
        var layout = VolcanoLayout.Of(site);
        var walk = Walks[which].Value;
        var tip = GateLanding(site);
        var toTip = walk[tip];
        foreach (var level in new[] { layout.GateHall, layout.Foundry, layout.Vault, layout.Gate })
        {
            // Every standing place on the story's floor, off the stairs, is reached before the arm's tip
            var onFloor = walk.Where(p => p.Key.S == 2 * level).ToList();
            Assert.True(onFloor.Count > 100, $"the story at {level} is hardly a floor");
            Assert.Contains(onFloor, p => p.Value < toTip);
        }
        // Each story lies under the one before it, the first under the throat
        Assert.True(layout.Top > layout.GateHall && layout.GateHall > layout.Foundry && layout.Foundry > layout.Vault
            && layout.Vault > layout.Gate);
        // The walk steps onto each hall at its balcony or its stairwell door in turn: the steps to reach a story's
        // posts never fall going down
        var last = 0;
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            var nearest = VolcanoRooms.Posts(site, floor).Min(p => walk[(p.X, p.Z, 2 * p.Y)]);
            Assert.True(nearest > last, $"hall {floor} is reached before the one above it");
            last = nearest;
        }
        Assert.True(toTip > last);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryOpenCellIsSealedFromTheTerrainButTowardTheSkyAndNoLavaLiesBesideAir(int which)
    {
        var site = Sites[which];
        var reach = VolcanoShape.DeepReach + 1;
        var top = VolcanoShaft.ThroatTop(site);
        var sides = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        var lava = 0;
        for (var y = VolcanoShape.ChamberBottom; y <= top; y++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var cell = At(site, x, y, z);
            if (cell is VolcanoCell.None || Rock(cell)) continue;
            foreach (var (sx, sy, sz) in sides)
            {
                var beside = At(site, x + sx, y + sy, z + sz);
                // The formatted message is built only on a failure: this loop classifies millions of cells
                if (cell != VolcanoCell.Lava)
                {
                    if (beside == VolcanoCell.None && y + sy <= top) Assert.Fail($"{cell} at {x},{y},{z} opens on the terrain");
                    continue;
                }
                lava++;
                // Lava is held on every side and from below: only its surface meets air
                if (sy <= 0 && beside != VolcanoCell.Lava && !Rock(beside))
                    Assert.Fail($"lava at {x},{y},{z} runs out into {beside}");
            }
        }
        Assert.True(lava > 0);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheVoidIsOpenFromTheCraterFloorToTheLavaOpeningAndRailedOnEveryFloor(int which)
    {
        var site = Sites[which];
        for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1; y <= site.Floor; y++)
            Assert.True(Open(site, site.Deep.AxisX, y, site.Deep.AxisZ), $"axis closed at {y}");
        Assert.Equal(VolcanoCell.Lava, At(site, site.Deep.AxisX, WorldGenerationConfig.VolcanoChamberLavaSurfaceY,
            site.Deep.AxisZ));
        // No standing place of the walk lies on the lip without a railing between it and the void: a body on the lip
        // would stand in the railing's own cell
        foreach (var (x, z, s) in Walks[which].Value.Keys)
        {
            var dx = (long)x - site.Deep.AxisX;
            var dz = (long)z - site.Deep.AxisZ;
            if (VolcanoShaft.OnLip(dx, dz) && (s + 1) >> 1 > VolcanoShape.ChamberTop)
                Assert.Fail($"the walk stands on the void's lip at {x},{z},{s}");
        }
        // And every floor of the lip that could be stood on carries one
        var walls = 0;
        for (var dx = -13; dx <= 13; dx++)
        for (var dz = -13; dz <= 13; dz++)
        {
            if (!VolcanoShaft.OnLip(dx, dz)) continue;
            for (var y = VolcanoShape.ChamberTop + 2; y <= VolcanoShaft.ThroatTop(site) + 1; y++)
            {
                var cell = At(site, site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz);
                var below = At(site, site.Deep.AxisX + dx, y - 1, site.Deep.AxisZ + dz);
                if (cell != VolcanoCell.Wall) continue;
                walls++;
                Assert.True(Rock(below) || below == VolcanoCell.Wall, $"a railing floats at {dx},{y},{dz}");
            }
        }
        Assert.True(walls > 0);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryChestStandsFlooredFacingOpenFloorWithTiersNeverFallingAndOneGuaranteedHeart(int which)
    {
        var site = Sites[which];
        var chests = VolcanoRooms.Chests(site);
        Assert.True(chests.Count > 1);
        var faces = new[] { (0, -1), (0, 1), (-1, 0), (1, 0) };
        var lastTier = 0;
        var hearts = 0;
        var lastY = int.MaxValue / 2;
        foreach (var (x, y, z, state) in chests)
        {
            Assert.Equal(VolcanoCell.Chest, At(site, x, y, z));
            Assert.True(Rock(At(site, x, y - 1, z)), $"the chest at {x},{y},{z} has no full floor");
            Assert.Equal(state, VolcanoShaft.ChestStateAt(site, x, y, z));
            var (fx, fz) = faces[state & 3];
            Assert.Equal(VolcanoCell.Air, At(site, x + fx, y, z + fz));
            var tier = ChestProfile.TierOf(state);
            if (tier >= WorldGenerationConfig.VolcanoChestTiers)
            {
                hearts++;
                tier -= WorldGenerationConfig.VolcanoChestTiers;
            }
            // Top down: the depth tiers never fall back
            Assert.True(y <= lastY + 1 && tier >= lastTier && tier < WorldGenerationConfig.VolcanoChestTiers);
            lastTier = tier;
            lastY = y;
        }
        Assert.Equal(1, hearts);
        Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, lastTier);
        // The arena's own chest is of the deepest tier and never the heart
        var (ax, ay, az) = VolcanoArena.ChestCellOf(site);
        Assert.Equal(VolcanoCell.Chest, At(site, ax, ay, az));
        Assert.True(Rock(At(site, ax, ay - 1, az)));
        Assert.True(VolcanoShaft.InArena(site, ax, ay, az));
        var arena = VolcanoShaft.ChestStateAt(site, ax, ay, az);
        Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, ChestProfile.TierOf(arena));
        Assert.Equal(VolcanoLayout.FaceToward(site.Deep.AxisX - ax, site.Deep.AxisZ - az), arena & 3);
        // On the far side of the arena from the entrance
        var (ex, ez) = VolcanoLayout.Forward(site);
        Assert.True((ax - site.Deep.AxisX) * ex + (az - site.Deep.AxisZ) * ez < -WorldGenerationConfig.VolcanoArenaRadius / 2);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void AWaystoneStandsInTheGateHallAndAnotherBeforeTheArenaAndNoGuardIsPostedBesideEither(int which)
    {
        var site = Sites[which];
        var layout = VolcanoLayout.Of(site);
        var stones = VolcanoShaft.WaystoneCells(site);
        Assert.Equal(2, stones.Count);
        foreach (var (x, y, z) in stones)
        {
            Assert.Equal(VolcanoCell.Waystone, At(site, x, y, z));
            Assert.Equal(VolcanoCell.WaystoneUpper, At(site, x, y + 1, z));
            Assert.True(Rock(At(site, x, y - 1, z)));
        }
        // One on the first floor under the crater, one level with the arena's gate
        Assert.Equal(layout.GateHall, stones[0].Y);
        Assert.Equal(VolcanoArena.DeckLevel, stones[1].Y);
        // The guards keep to their halls: none on the arena, none on the gate's level, none within a few blocks of a
        // waystone, and every post is a plain floor under a body's height of air
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            var posts = VolcanoRooms.Posts(site, floor);
            Assert.NotEmpty(posts);
            foreach (var (px, py, pz, _) in posts)
            {
                Assert.Equal(VolcanoRooms.Level(layout, floor), py);
                Assert.False(VolcanoShaft.InArena(site, px, py, pz));
                Assert.True(Rock(At(site, px, py - 1, pz)));
                for (var up = 0; up < 3; up++) Assert.Equal(VolcanoCell.Air, At(site, px, py + up, pz));
                foreach (var (x, y, z) in stones)
                    Assert.True(y != py || Math.Abs(x - px) + Math.Abs(z - pz) > 8, "a guard is posted at a waystone");
            }
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheGateOpensLevelWithAndInLineWithTheEntranceWalk(int which)
    {
        var site = Sites[which];
        var (fx, fz) = VolcanoLayout.Forward(site);
        var tip = GateLanding(site);
        var walk = Walks[which].Value;
        var (wx, _, wz) = VolcanoShaft.WaystoneCells(site)[1];
        var room = (wx - site.Deep.AxisX) * fx + (wz - site.Deep.AxisZ) * fz;
        Assert.True(room > WorldGenerationConfig.VolcanoChamberRadius, "the antechamber lies inside the chamber");
        // Straight out along the entrance walk's line, level all the way through the wall into the antechamber
        for (var along = WorldGenerationConfig.VolcanoArenaRadius; along <= room; along++)
            Assert.True(walk.ContainsKey((site.Deep.AxisX + fx * along, site.Deep.AxisZ + fz * along, tip.S)),
                $"the way in breaks {along} blocks out");
        // The gallery before the gate is footing like the walk it continues
        var mid = (WorldGenerationConfig.VolcanoArenaRadius + WorldGenerationConfig.VolcanoChamberRadius) / 2;
        Assert.True(VolcanoArena.FootingDistance(site, fx * mid, fz * mid) < 0);
        Assert.True(VolcanoShaft.InArena(site, site.Deep.AxisX + fx * mid, (tip.S + 1) >> 1, site.Deep.AxisZ + fz * mid));
    }

    // Every column of the arena inside the gallery, axis-relative
    private static IEnumerable<(int Dx, int Dz)> ArenaColumns()
    {
        const int reach = WorldGenerationConfig.VolcanoArenaRadius;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            if (PixelCircle.Contains(reach, dx, dz)) yield return (dx, dz);
    }

    private static bool IsDeck(VolcanoArenaZone zone) => zone is VolcanoArenaZone.Core or VolcanoArenaZone.Span
        or VolcanoArenaZone.Ring or VolcanoArenaZone.Wing;

    /// <summary>Every standing place of the arena a body walks to from the gate (half a block up or down per step), with
    /// the deck <paramref name="whole"/> or with every breakable piece gone.</summary>
    private static HashSet<(int X, int Z, int S)> ArenaWalk(VolcanoSite site, bool whole)
    {
        var start = GateLanding(site);
        Assert.True(Stands(site, start.X, start.Z, start.S), "the gate opens onto no floor");
        var seen = new HashSet<(int X, int Z, int S)> { start };
        var queue = new Queue<(int X, int Z, int S)>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            for (var ns = at.S - 1; ns <= at.S + 1; ns++)
            {
                var next = (X: at.X + dx, Z: at.Z + dz, S: ns);
                var feet = (ns + 1) >> 1;
                if (seen.Contains(next) || !VolcanoShaft.InArena(site, next.X, feet, next.Z)
                    || !Stands(site, next.X, next.Z, ns)) continue;
                if (!whole && VolcanoArena.PieceAt(site, next.X, feet - 1, next.Z) >= 0) continue;
                seen.Add(next);
                queue.Enqueue(next);
            }
        }
        return seen;
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheDeckHangsOnClearAirOverOneFlatLakeAndOnlyTheShoreMeetsTheLava(int which)
    {
        var site = Sites[which];
        var surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
        var decks = 0;
        foreach (var (dx, dz) in ArenaColumns())
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var zone = VolcanoArena.ZoneAt(site, dx, dz);
            // One level of lava wherever the lake reaches, under the deck too, with lava under it to glide through; rock
            // meets it only at its round edge
            var lake = PixelCircle.Contains(VolcanoArena.PoolRadius, dx, dz);
            Assert.Equal(lake ? VolcanoCell.Lava : VolcanoCell.Lining, At(site, x, surface, z));
            if (lake) Assert.Equal(VolcanoCell.Lava, At(site, x, surface - 1, z));
            if (zone == VolcanoArenaZone.Lava)
            {
                // Open to the roof where no deck hangs, but for a chain's strand and its brazier
                for (var y = surface + 1; y <= VolcanoArena.DeckLevel + 3; y++)
                    Assert.True(At(site, x, y, z) is VolcanoCell.Air or VolcanoCell.Chain or VolcanoCell.Brazier);
                continue;
            }
            if (!IsDeck(zone)) continue;
            decks++;
            // Nothing but air, or a chain's strand, between the lava and the deck, and the deck one block thick
            for (var y = surface + 1; y < VolcanoArena.DeckLevel - 1; y++)
                Assert.True(At(site, x, y, z) is VolcanoCell.Air or VolcanoCell.Chain, $"the deck touches down at {x},{y},{z}");
            var deck = At(site, x, VolcanoArena.DeckLevel - 1, z);
            Assert.True(Rock(deck) || deck == VolcanoCell.Chain, $"a hole in the deck at {x},{z}");
        }
        Assert.True(decks > 0);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheBreakablePiecesAreTheCrackedDeckAndWhatNeverBreaksStillJoinsTheGateTheCoreTheChestAndTheShore(int which)
    {
        var site = Sites[which];
        var cells = new HashSet<(int X, int Y, int Z)>();
        var names = new HashSet<string>();
        for (var piece = 0; piece < VolcanoArena.BreakablePieces; piece++)
        {
            Assert.True(names.Add(VolcanoArena.PieceName(piece)));
            var own = VolcanoArena.PieceCells(site, piece);
            Assert.NotEmpty(own);
            foreach (var (x, y, z) in own)
            {
                Assert.Equal(IsRib(site, x, z) ? VolcanoCell.Slab : VolcanoCell.Cracked, At(site, x, y, z));
                Assert.Equal(piece, VolcanoArena.PieceAt(site, x, y, z));
                Assert.True(cells.Add((x, y, z)), "two pieces share a cell");
            }
        }
        // Every cracked block and every rib is some piece's, and nothing else is
        foreach (var (dx, dz) in ArenaColumns())
        for (var y = VolcanoArena.LavaTop; y <= VolcanoArena.DeckLevel + 3; y++)
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var cracked = At(site, x, y, z) == VolcanoCell.Cracked || (y == VolcanoArena.DeckLevel - 1 && IsRib(site, x, z));
            Assert.Equal(cracked, cells.Contains((x, y, z)));
            if (!cracked) Assert.Equal(-1, VolcanoArena.PieceAt(site, x, y, z));
        }

        var bare = ArenaWalk(site, false);
        Assert.True(bare.Count < ArenaWalk(site, true).Count);
        var (cx, cy, cz) = VolcanoArena.ChestCellOf(site);
        Assert.Contains(bare, p => (p.S + 1) >> 1 == cy && Math.Abs(p.X - cx) + Math.Abs(p.Z - cz) == 1);
        // All the deck that never breaks hangs together, and the whole shore is reached by its stairs
        foreach (var (dx, dz) in ArenaColumns())
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var zone = VolcanoArena.ZoneAt(site, dx, dz);
            if (zone is VolcanoArenaZone.Core or VolcanoArenaZone.Span && Stands(site, x, z, 2 * VolcanoArena.DeckLevel))
                Assert.Contains((x, z, 2 * VolcanoArena.DeckLevel), bare);
            if (zone == VolcanoArenaZone.Shore) Assert.Contains((x, z, 2 * VolcanoArena.LavaTop), bare);
        }
        Assert.Contains(bare, p => VolcanoArena.ZoneAt(site, p.X - site.Deep.AxisX, p.Z - site.Deep.AxisZ) == VolcanoArenaZone.Core);
    }

    private static bool IsRib(VolcanoSite site, int x, int z) =>
        VolcanoArena.ZoneAt(site, x - site.Deep.AxisX, z - site.Deep.AxisZ) == VolcanoArenaZone.Rib;

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheRibsAreSingleStubsOfHalfSlabsWithOpenLavaRoundEachNeverARimAndNoneInTheWell(int which)
    {
        var site = Sites[which];
        var whole = ArenaWalk(site, true);
        var ribs = ArenaColumns().Where(c => VolcanoArena.ZoneAt(site, c.Dx, c.Dz) == VolcanoArenaZone.Rib).ToHashSet();
        Assert.NotEmpty(ribs);
        int PieceOf((int Dx, int Dz) c) =>
            VolcanoArena.PieceAt(site, site.Deep.AxisX + c.Dx, VolcanoArena.DeckLevel - 1, site.Deep.AxisZ + c.Dz);

        var ribsOf = new Dictionary<int, int>();
        var left = ribs.ToHashSet();
        while (left.Count > 0)
        {
            // One rib: every rib cell that touches another, by a corner too, so two that touch would read as one
            var rib = new List<(int Dx, int Dz)> { left.First() };
            left.Remove(rib[0]);
            for (var i = 0; i < rib.Count; i++)
                for (var dx = -1; dx <= 1; dx++)
                for (var dz = -1; dz <= 1; dz++)
                    if (left.Remove((rib[i].Dx + dx, rib[i].Dz + dz))) rib.Add((rib[i].Dx + dx, rib[i].Dz + dz));
            Assert.True(rib.All(c => c.Dx == rib[0].Dx) || rib.All(c => c.Dz == rib[0].Dz), "a rib is wider than a block");
            var piece = Assert.Single(rib.Select(PieceOf).Distinct());
            Assert.NotEqual(-1, piece);
            ribsOf[piece] = ribsOf.GetValueOrDefault(piece) + 1;

            // It hangs on one block of its own piece, and all its other sides are open lava
            var round = rib.SelectMany(c => Sides.Select(s => (Dx: c.Dx + s.X, Dz: c.Dz + s.Z))).Where(c => !ribs.Contains(c)).ToList();
            var root = Assert.Single(round, c => IsDeck(VolcanoArena.ZoneAt(site, c.Dx, c.Dz)));
            Assert.Equal(piece, PieceOf(root));
            Assert.All(round.Where(c => c != root), c => Assert.Equal(VolcanoArenaZone.Lava, VolcanoArena.ZoneAt(site, c.Dx, c.Dz)));
            foreach (var (dx, dz) in rib)
            {
                var (x, z) = (site.Deep.AxisX + dx, site.Deep.AxisZ + dz);
                Assert.False(VolcanoArena.InOpening(site, x, VolcanoArena.LavaTop, z), "a rib over the well");
                // A half block under the deck, over clear air: walked out onto without a jump
                Assert.Equal(VolcanoCell.Slab, At(site, x, VolcanoArena.DeckLevel - 1, z));
                for (var y = VolcanoArena.LavaTop; y < VolcanoArena.DeckLevel - 1; y++) Assert.Equal(VolcanoCell.Air, At(site, x, y, z));
                Assert.Contains((x, z, 2 * VolcanoArena.DeckLevel - 1), whole);
            }
        }

        // Most of every piece's edge over the lake stays bare
        foreach (var (piece, count) in ribsOf)
        {
            var edge = ArenaColumns().Count(c => PieceOf(c) == piece && !ribs.Contains(c)
                && Sides.Any(s => VolcanoArena.ZoneAt(site, c.Dx + s.X, c.Dz + s.Z) is VolcanoArenaZone.Lava or VolcanoArenaZone.Rib));
            Assert.True(3 * count <= edge, $"{count} ribs on the {edge} edge blocks of {VolcanoArena.PieceName(piece)}");
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void AtEveryStationASwordReachesTheBossFromTheDecksEdgeAndInABayFromARibAndFromTwoPieces(int which)
    {
        var site = Sites[which];
        const float middle = VolcanoArena.LavaTop + MagmaElementalConfig.Height * 0.5f;
        var spots = VolcanoArena.RisingSpots(site);
        var whole = ArenaWalk(site, true);
        for (var i = 0; i < spots.Count; i++)
        {
            var (sx, sz) = spots[i];
            var struck = whole.Where(p =>
            {
                double dx = p.X - site.Deep.AxisX - sx, dz = p.Z - site.Deep.AxisZ - sz, dy = p.S * 0.5 + Camera.EyeHeight - middle;
                return Math.Sqrt(dx * dx + dy * dy + dz * dz) <= Combat.PunchReach;
            }).Select(p => (p.X, p.Z)).ToList();
            Assert.NotEmpty(struck);
            output.WriteLine($"site {which} station {i}: a sword reaches it from {struck.Count} blocks, {VolcanoArena.FootingDistance(site, sx, sz):F1} to the nearest footing");
            if (i == 0) continue;
            Assert.Contains(struck, p => IsRib(site, p.X, p.Z));
            // From the deck itself too, on more than one piece: one that falls does not put it out of reach
            Assert.True(struck.Where(p => !IsRib(site, p.X, p.Z))
                .Select(p => VolcanoArena.PieceAt(site, p.X, VolcanoArena.DeckLevel - 1, p.Z)).Distinct().Count() > 1);
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheBossesBoxMeetsNoBlockAndNoChainAtAnyStation(int which)
    {
        var site = Sites[which];
        const float half = MagmaElementalConfig.HalfExtent;
        foreach (var (sx, sz) in VolcanoArena.RisingSpots(site))
            for (var dx = (int)Math.Round(sx - half); dx <= (int)Math.Round(sx + half); dx++)
            for (var dz = (int)Math.Round(sz - half); dz <= (int)Math.Round(sz + half); dz++)
            for (var y = VolcanoArena.LavaTop; y < VolcanoArena.LavaTop + MagmaElementalConfig.Height; y++)
                Assert.Equal(VolcanoCell.Air, At(site, site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz));
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void ABodyInTheLakeIsNeverFarFromTheShoreOrAChainUpOntoDeckThatNeverBreaks(int which)
    {
        var site = Sites[which];
        var bare = ArenaWalk(site, false);
        var whole = ArenaWalk(site, true);
        var exits = new List<(int Dx, int Dz)>();
        var standing = new List<(int Dx, int Dz)>();
        foreach (var (dx, dz) in ArenaColumns())
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            if (VolcanoArena.ZoneAt(site, dx, dz) == VolcanoArenaZone.Shore)
            {
                exits.Add((dx, dz));
                standing.Add((dx, dz));
            }
            if (At(site, x, VolcanoArena.LavaTop, z) != VolcanoCell.Chain) continue;
            // A strand that reaches the lava runs unbroken up through the deck, beside deck that never breaks
            for (var y = VolcanoArena.LavaTop; y <= VolcanoArena.DeckLevel; y++)
                Assert.Equal(VolcanoCell.Chain, At(site, x, y, z));
            // It comes up beside deck: deck that never breaks, or (off the outer ring's rim) the ring while it stands
            var sides = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            Assert.Contains(sides, n => whole.Contains((x + n.Item1, z + n.Item2, 2 * VolcanoArena.DeckLevel)));
            standing.Add((dx, dz));
            if (sides.Any(n => bare.Contains((x + n.Item1, z + n.Item2, 2 * VolcanoArena.DeckLevel)))) exits.Add((dx, dz));
        }
        // Wherever a body can be knocked in (under the deck, or within a throw of any footing): a few strokes to a way up
        var knock = VolcanoArena.PoolRadius / 8.0;
        var longest = 0.0;
        var reach = VolcanoArena.PoolRadius / 3.0;
        foreach (var (dx, dz) in ArenaColumns())
        {
            if (!PixelCircle.Contains(VolcanoArena.PoolRadius, dx, dz) || VolcanoArena.FootingDistance(site, dx, dz) > knock) continue;
            var nearest = exits.Min(e => Math.Sqrt((e.Dx - dx) * (e.Dx - dx) + (e.Dz - dz) * (e.Dz - dz)));
            Assert.True(nearest <= reach, $"{nearest:F1} blocks from {dx},{dz} to the nearest way up");
            // While the deck stands the ways up off its rim count too, and the way is shorter
            var near = standing.Min(e => Math.Sqrt((e.Dx - dx) * (e.Dx - dx) + (e.Dz - dz) * (e.Dz - dz)));
            Assert.True(near <= VolcanoArena.PoolRadius / 4.0, $"{near:F1} blocks from {dx},{dz} to the nearest way up with the deck whole");
            longest = Math.Max(longest, near);
        }
        output.WriteLine($"site {which}: the longest way up with the deck whole is {longest:F1} blocks");
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheBossRisesInTheWellOrInOpenBaysOfTheLakeWithFootingInItsArmsReach(int which)
    {
        var site = Sites[which];
        var spots = VolcanoArena.RisingSpots(site);
        // The well first, where it sleeps, and at least four more
        Assert.Equal((0d, 0d), spots[0]);
        var (ox, oy, oz) = VolcanoArena.OpeningCell(site);
        Assert.True(VolcanoArena.InOpening(site, ox, oy, oz));
        Assert.Equal(VolcanoCell.Lava, At(site, ox, oy, oz));
        Assert.True(spots.Count >= 5);
        foreach (var (x, z) in spots)
        {
            Assert.Equal(VolcanoArenaZone.Lava, VolcanoArena.ZoneAt(site, x, z));
            Assert.True(VolcanoArena.IsOpenLava(site, x, z, MagmaElementalConfig.HalfExtent), $"no room to rise at {x},{z}");
            Assert.True(VolcanoArena.FootingDistance(site, x, z) <= MagmaElementalConfig.MeleeReach,
                $"no footing in reach of {x},{z}");
        }
        for (var i = 0; i < spots.Count; i++)
        for (var j = i + 1; j < spots.Count; j++)
            Assert.True(Math.Abs(spots[i].X - spots[j].X) + Math.Abs(spots[i].Z - spots[j].Z) > 2 * MagmaElementalConfig.HalfExtent);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheFootingAndGroundQueriesMatchTheCells(int which)
    {
        var site = Sites[which];
        foreach (var (dx, dz) in ArenaColumns())
        {
            var zone = VolcanoArena.ZoneAt(site, dx, dz);
            var distance = VolcanoArena.FootingDistance(site, dx, dz);
            // A column well inside the footing reads as on it, one well off it as open lava
            if (distance < -0.8) Assert.True(zone != VolcanoArenaZone.Lava, $"{dx},{dz} reads {distance} but is open lava");
            if (distance > 0.8) Assert.True(zone == VolcanoArenaZone.Lava, $"{dx},{dz} reads {distance} but is {zone}");
            if (zone == VolcanoArenaZone.Lava) Assert.Equal(VolcanoArena.LavaTop, VolcanoArena.GroundHeight(site, dx, dz));
        }
        // A body stands at the ground's height everywhere it walks, but on the shore under a span
        foreach (var p in ArenaWalk(site, true))
        {
            var dx = p.X - site.Deep.AxisX;
            var dz = p.Z - site.Deep.AxisZ;
            var ground = (int)Math.Round(2 * VolcanoArena.GroundHeight(site, dx, dz));
            Assert.True(p.S == ground || (IsDeck(VolcanoArena.ZoneAt(site, dx, dz)) && p.S == 2 * VolcanoArena.LavaTop),
                $"a body stands at {p.S * 0.5} over {dx},{dz}, the ground reads {ground * 0.5}");
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryRoundEdgeOfTheArenaAndTheChamberIsAPixelCircle(int which)
    {
        var site = Sites[which];
        var surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
        int ax = site.Deep.AxisX, az = site.Deep.AxisZ;
        // The lake, the well through the deck, and the chamber's own outline at a few heights
        PixelRound.AssertRound((a, b) => At(site, ax + a, surface, az + b) == VolcanoCell.Lava, "the lake");
        PixelRound.AssertRound((a, b) => Math.Abs(a) + Math.Abs(b) < WorldGenerationConfig.VolcanoArenaCoreRadius
            && At(site, ax + a, VolcanoArena.DeckLevel - 1, az + b) == VolcanoCell.Air, "the well");
        foreach (var up in new[] { 8, 14 })
            PixelRound.AssertRound((a, b) => At(site, ax + a, VolcanoArena.DeckLevel + up, az + b)
                is VolcanoCell.Air or VolcanoCell.Chain, $"the chamber {up} over the deck");
        // The deck's rings and the shore are discs' differences, whatever pieces they are cut into
        const int reach = WorldGenerationConfig.VolcanoArenaRadius + 3;
        for (var a = -reach; a <= reach; a++)
        for (var b = -reach; b <= reach; b++)
        {
            var zone = VolcanoArena.ZoneAt(site, a, b);
            var well = PixelCircle.Contains(WorldGenerationConfig.VolcanoArenaWellRadius, a, b);
            var core = PixelCircle.Contains(WorldGenerationConfig.VolcanoArenaCoreRadius, a, b);
            var rim = PixelCircle.Contains(WorldGenerationConfig.VolcanoArenaDeckRadius, a, b);
            var lake = PixelCircle.Contains(VolcanoArena.PoolRadius, a, b);
            var shore = PixelCircle.Contains(WorldGenerationConfig.VolcanoArenaRadius, a, b);
            Assert.Equal(core && !well, zone == VolcanoArenaZone.Core);
            if (zone == VolcanoArenaZone.Ring) Assert.True(rim && !core);
            if (rim && !core) Assert.True(zone is VolcanoArenaZone.Ring or VolcanoArenaZone.Span);
            if (zone == VolcanoArenaZone.Lava) Assert.True(lake);
            if (zone == VolcanoArenaZone.Shore) Assert.True(shore && !lake);
            if (zone is VolcanoArenaZone.Gallery or VolcanoArenaZone.Ramp && !shore) Assert.False(IsDeck(zone));
            if (!shore) Assert.True(zone is VolcanoArenaZone.Gallery or VolcanoArenaZone.Ramp);
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheCraterFloorIsWholeButForTheHoleAndTheSlotTheStairsComeUpThrough(int which)
    {
        var site = Sites[which];
        var top = VolcanoShaft.ThroatTop(site);
        var slot = 0;
        for (var dx = -WorldGenerationConfig.VolcanoThroatRadius; dx <= WorldGenerationConfig.VolcanoThroatRadius; dx++)
        for (var dz = -WorldGenerationConfig.VolcanoThroatRadius; dz <= WorldGenerationConfig.VolcanoThroatRadius; dz++)
        {
            const int flat = WorldGenerationConfig.VolcanoThroatRadius - 2;
            if (PixelCircle.Contains(WorldGenerationConfig.VolcanoShaftVoidRadius, dx, dz)
                || dx * dx + dz * dz > flat * flat) continue;
            var cell = At(site, site.Deep.AxisX + dx, top, site.Deep.AxisZ + dz);
            if (Rock(cell)) continue;
            // An opening in the floor lies in the stair band and has the stair's own floor a headroom or less under it
            slot++;
            Assert.True(PixelCircle.Contains(WorldGenerationConfig.VolcanoShaftStairRadius, dx, dz));
            var floored = Enumerable.Range(1, WorldGenerationConfig.VolcanoShaftHeadroom + 1)
                .Any(down => At(site, site.Deep.AxisX + dx, top - down, site.Deep.AxisZ + dz)
                    is VolcanoCell.Lining or VolcanoCell.Magma or VolcanoCell.Ember or VolcanoCell.Slab);
            Assert.True(floored, $"the crater floor drops away at {dx},{dz}");
        }
        Assert.True(slot > 0, "the stairs never come up through the crater floor");
    }

    [Fact]
    public void DeepOwnedBoxesCoverEveryOwnedCellWithoutChangingSurfaceOnlySites()
    {
        var site = Sites[0];
        var reach = VolcanoShape.DeepReach;
        var (ax, az) = (site.Deep.AxisX, site.Deep.AxisZ);
        var mid = WorldGenerationConfig.VolcanoChamberCenterY;
        Assert.True(VolcanoShape.InDeepBox(site, ax + reach, mid, az, ax + reach, mid, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax + reach + 1, mid, az, ax + reach + 3, mid, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax, VolcanoShaft.Top(site) + 1, az, ax, site.Floor + 9, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax, VolcanoShape.ChamberBottom - 9, az, ax, VolcanoShape.ChamberBottom - 1, az));
        Assert.False(VolcanoShape.InDeepBox(SurfaceOnly, -50, mid, -50, 50, mid, 50));
        Assert.Equal(VolcanoCell.None, VolcanoShape.Classify(SurfaceOnly, 0, mid, 0, SurfaceOnly.Floor));
        // Every cell the dungeon owns under the crater floor lies inside its box.
        for (var y = VolcanoShape.ChamberBottom - 2; y <= VolcanoShaft.Top(site); y++)
        for (var dx = -reach - 2; dx <= reach + 2; dx++)
        for (var dz = -reach - 2; dz <= reach + 2; dz++)
            if (y < VolcanoShaft.ThroatTop(site) - WorldGenerationConfig.VolcanoLiningThickness
                && At(site, ax + dx, y, az + dz) != VolcanoCell.None
                && !VolcanoShape.InDeepBox(site, ax + dx, y, az + dz, ax + dx, y, az + dz))
                Assert.Fail($"an owned cell outside the deep box at {dx},{y},{dz}");
    }

    [Fact]
    public void DeepVolumeRespectsConfigRelations()
    {
        Assert.True(VolcanoShape.ChamberBottom > WorldGenerationConfig.BarrierTopY + 1);
        // The stamp finds its site with one cone lookup from a chunk's center: the whole dungeon lies well inside the
        // smallest cone, and the throat inside the smallest crater, so the funnel has room to slope
        Assert.True(VolcanoShape.DeepReach + 2 + 11 < WorldGenerationConfig.VolcanoMinRadius / 2);
        Assert.True(VolcanoShaft.ThroatRadius + 4 < WorldGenerationConfig.VolcanoMinCraterRadius);
        Assert.True(WorldGenerationConfig.VolcanoShaftStairRadius + WorldGenerationConfig.VolcanoShaftLining
            < VolcanoShaft.ThroatRadius);
        Assert.True(WorldGenerationConfig.VolcanoArenaRadius < WorldGenerationConfig.VolcanoChamberRadius - 4);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY >
            WorldGenerationConfig.VolcanoChamberCenterY - WorldGenerationConfig.VolcanoChamberHalfHeight + 1);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY < WorldGenerationConfig.VolcanoChamberCenterY);
        // The vault's floor clears the chamber's roof, and the second helix runs from one balcony's edge to the next
        Assert.True(VolcanoLayout.VaultLevel - 1 - WorldGenerationConfig.VolcanoShaftLining > VolcanoShape.ChamberTop);
        Assert.Equal(VolcanoShaft.ArrivalStep - VolcanoShaft.DepartureStep, 2 * WorldGenerationConfig.VolcanoFoundryRise);
        Assert.Equal(0, WorldGenerationConfig.VolcanoVaultRise % WorldGenerationConfig.VolcanoStairwellLoopDrop);
        // Every legal summit leaves the first helix its least drop, and the descent stays a fraction of the mountain
        foreach (var site in Sites)
        {
            var layout = VolcanoLayout.Of(site);
            Assert.True(layout.Top + 1 - layout.GateHall >= WorldGenerationConfig.VolcanoHelixMinDrop);
            Assert.InRange(layout.Top + 1 - layout.Gate, 85, 135);
        }
    }
}
