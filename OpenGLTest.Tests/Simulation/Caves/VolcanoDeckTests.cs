using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The volcano arena's breaking deck in the real chamber's generated cells (<see cref="VolcanoDeck"/> writing what a
/// fight's <see cref="MagmaBreaks"/> decides): a piece cracks, glows and only then falls, never more of them than the
/// phase allows; the arena's blocks drop nothing and a player's block drops as its item; every write is saved and
/// journaled for the clients; with the fight over the deck grows back exactly, a few cells at a time, round a player's
/// block and a standing body; and a fight that begins on a broken deck (a save loaded, a chunk back) takes it as it is.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoDeckTests
{
    private const float Step = 0.05f;

    public VolcanoDeckTests() => TestContent.EnsureLoaded();

    private static ushort Cracking => ContentRegistry.RequireBlock("cracking_basalt").Id;
    private static ushort Breaking => ContentRegistry.RequireBlock("breaking_basalt").Id;
    private static ushort CrackingRib => ContentRegistry.RequireBlock("cracking_basalt_slab").Id;
    private static ushort BreakingRib => ContentRegistry.RequireBlock("breaking_basalt_slab").Id;
    private static ushort Cobblestone => ContentRegistry.RequireBlock("cobblestone").Id;

    /// <summary>The seed-1337 chamber's deck in generated chunks, with the cave mobs, the summoner and the deck's
    /// writer over it.</summary>
    private sealed class Chamber
    {
        public readonly VolcanoSite Site;
        public readonly ChunkManager Chunks = new(null!);
        public readonly DropManager Drops = new();
        public readonly List<(int X, int Y, int Z, ushort Id)> Journal = [];
        public readonly List<(int X, int Y, int Z)>[] Pieces;
        public readonly StubTarget Fighter;
        public CaveMobManager Mobs = null!;
        public VolcanoDeck Deck = null!;
        public MagmaElemental Boss = null!;

        public Chamber(VolcanoSite site)
        {
            Site = site;
            Chunks.CellWrites.Written = (x, y, z, id, _) => Journal.Add((x, y, z, id));
            Pieces = Enumerable.Range(0, VolcanoArena.BreakablePieces).Select(p => VolcanoArena.PieceCells(site, p)).ToArray();
            foreach (var (x, y, z) in Pieces.SelectMany(p => p)) Load(x, y, z);
            // On the outer ring, in the middle of its first eighth: in the arms' reach from the well
            var arena = MagmaArena.Of(site);
            var (sin, cos) = MathF.SinCos(arena.SectorYaw(0));
            var spot = arena.Center + new Vector2(cos, sin) * 13.5f;
            Fighter = new StubTarget(StubTarget.EyeAt(new Vector3(spot.X, VolcanoArena.DeckLevel, spot.Y)));
            Summon();
        }

        /// <summary>A fresh boss and writer over the same cells: what a loaded save brings back.</summary>
        public void Summon()
        {
            Mobs = new CaveMobManager(null, null, null, elementalType: EntityRegistry.Require(MagmaElemental.EntityName));
            var ticks = new RandomTickManager(Drops, new FluidManager(), new LeafDecayManager(), new FallingBlockManager());
            Deck = new VolcanoDeck(Mobs, ticks.Cells, Drops);
            var (x, y, z) = VolcanoArena.OpeningCell(Site);
            Boss = (MagmaElemental)Mobs.Spawn(MagmaElemental.EntityName,
                new Vector3(x + 0.5f, y + 1 + MagmaElementalConfig.SubmergedHeight * 0.5f, z + 0.5f), tier: 0)!;
        }

        private Chunk Load(int x, int y, int z)
        {
            var key = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (Chunks.Chunks.TryGetValue(key, out var chunk)) return chunk;
            chunk = new Chunk(null!, key, generateBlockData: false) { WriteHook = Chunks.CellWrites };
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunk.IsBlockDataReady = true;
            Chunks.Chunks[key] = chunk;
            return chunk;
        }

        public ushort At((int X, int Y, int Z) cell)
        {
            Assert.True(Chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _));
            return id;
        }

        public void Set((int X, int Y, int Z) cell, ushort id) =>
            Load(cell.X, cell.Y, cell.Z).SetBlockRaw(cell.X & Chunk.SizeMask, cell.Y & Chunk.SizeMask, cell.Z & Chunk.SizeMask, id, 0);

        public ushort Original((int X, int Y, int Z) cell) => VolcanoStamp.OriginalAt(Site, cell.X, cell.Y, cell.Z).Block;

        public bool IsRib((int X, int Y, int Z) cell) => VolcanoArena.TryRibRoot(Site, cell.X, cell.Z, out _);

        public bool IsWhole(int piece) => Pieces[piece].All(c => At(c) == Original(c));

        public bool IsGone(int piece) => Pieces[piece].All(c => At(c) == 0);

        public void Tick(params IMobTarget[] targets)
        {
            Mobs.Update(Step, Chunks, Drops, targets);
            Deck.Update(Step, Chunks, targets);
        }

        /// <summary>Fights, the fighter standing still, until a piece has fallen; which.</summary>
        public int FightUntilAPieceFalls(Action? eachTick = null)
        {
            for (var frame = 0; frame < (int)(240f / Step); frame++)
            {
                Tick(Fighter);
                eachTick?.Invoke();
                for (var piece = 0; piece < Pieces.Length; piece++)
                    if (IsGone(piece)) return piece;
            }
            Assert.Fail("no piece of the deck ever fell");
            return -1;
        }
    }

    private static void InChamber(Action<Chamber> test) => VolcanoBossTests.WithSite(site => test(new Chamber(site)));

    [Fact]
    public void TheDeckIsGeneratedWholeAndEveryPieceHasCells() => InChamber(chamber =>
    {
        Assert.All(chamber.Pieces, cells => Assert.NotEmpty(cells));
        for (var piece = 0; piece < chamber.Pieces.Length; piece++)
        {
            Assert.True(chamber.IsWhole(piece));
            Assert.All(chamber.Pieces[piece], c => Assert.NotEqual(0, chamber.Original(c)));
        }
    });

    [Fact]
    public void WhereverItDiesItsLootLiesOnDeckThatNeverBreaksAndHasNoOpening() => InChamber(chamber =>
    {
        var arena = MagmaArena.Of(chamber.Site);
        var lava = ContentRegistry.RequireBlock("lava").Id;
        // Every place it can stand, and every bearing a glide between two of them can leave it at
        var bodies = arena.Stations.ToList();
        for (var degrees = 0; degrees < 360; degrees += 3)
        {
            var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180f);
            bodies.Add(arena.Center + new Vector2(cos, sin) * 22f);
        }

        Assert.All(bodies, body =>
        {
            var loot = MagmaFight.LootPointFor(arena, body);
            var (x, z) = ((int)MathF.Floor(loot.X), (int)MathF.Floor(loot.Z));
            var under = (int)MathF.Floor(loot.Y) - 2;
            // Footing right under it, of the arena's own and not a piece that can fall
            var footing = VolcanoStamp.OriginalAt(chamber.Site, x, under, z).Block;
            Assert.True(footing != 0 && footing != lava, $"no footing under the loot at {x},{under},{z}");
            Assert.Equal(-1, VolcanoArena.PieceAt(chamber.Site, x, under, z));
            // And open air to lie in
            Assert.Equal(0, VolcanoStamp.OriginalAt(chamber.Site, x, under + 1, z).Block);
            Assert.Equal(0, VolcanoStamp.OriginalAt(chamber.Site, x, under + 2, z).Block);
        });
    });

    [Fact]
    public void APieceCracksThenGlowsThenFallsUnderTheCapDroppingNothingSavedAndJournaled() => InChamber(chamber =>
    {
        var cracked = new Dictionary<int, float>();
        var glowed = new HashSet<int>();
        var clock = 0f;
        var fallen = chamber.FightUntilAPieceFalls(() =>
        {
            clock += Step;
            var broken = 0;
            for (var piece = 0; piece < chamber.Pieces.Length; piece++)
            {
                if (chamber.IsWhole(piece)) continue;
                broken++;
                var sample = chamber.At(chamber.Pieces[piece][0]);
                if (sample == Cracking) cracked.TryAdd(piece, clock);
                if (sample == Breaking) glowed.Add(piece);
            }
            Assert.True(broken <= MagmaElementalConfig.BreakCap[MagmaElementalConfig.PhaseIndex(chamber.Boss.Phase)],
                $"{broken} pieces broken in phase {chamber.Boss.Phase}");
        });

        // Nobody drops without warning: it showed its cracks, then glowed, for a good while before it went
        Assert.True(cracked.ContainsKey(fallen), "the piece fell without cracking first");
        Assert.Contains(fallen, glowed);
        Assert.True(clock - cracked[fallen] >= 2f * MagmaElementalConfig.MinAnnounceSeconds);
        // The arena's own blocks leave nothing behind
        Assert.Empty(chamber.Drops.Drops);
        // Every cell went through the raw writers: saved with its chunk and journaled for the clients
        foreach (var (x, y, z) in chamber.Pieces[fallen])
        {
            Assert.Contains((x, y, z, (ushort)0), chamber.Journal);
            Assert.Contains((x, y, z, chamber.IsRib((x, y, z)) ? CrackingRib : Cracking), chamber.Journal);
            var key = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            Assert.True(chamber.Chunks.Chunks[key].ModifiedSinceSave);
        }
        // Only breakable pieces ever change: the core and the spans stand
        Assert.All(chamber.Journal, w => Assert.NotEqual(-1, VolcanoArena.PieceAt(chamber.Site, w.X, w.Y, w.Z)));
    });

    [Fact]
    public void ARibCracksGlowsFallsAndGrowsBackWithThePieceItHangsOnAsAHalfBlockAndNeverAlone() => InChamber(chamber =>
    {
        void RibsFollowTheirPieces()
        {
            foreach (var cells in chamber.Pieces)
            foreach (var cell in cells)
            {
                if (!VolcanoArena.TryRibRoot(chamber.Site, cell.X, cell.Z, out var root)) continue;
                var (rib, on) = (chamber.At(cell), chamber.At((root.X, cell.Y, root.Z)));
                if (on == 0) Assert.Equal(0, rib);
                // Whoever stands on it is never lifted: it stays a half block until it goes
                if (rib != 0) Assert.False(BlockType.FullCubeById[rib], "a rib turned into a full block");
                // While the fight breaks a piece its ribs show the same stage
                if (!chamber.Boss.Dormant && on == Cracking) Assert.Equal(CrackingRib, rib);
                if (!chamber.Boss.Dormant && on == Breaking) Assert.Equal(BreakingRib, rib);
            }
        }

        Assert.All(chamber.Pieces, cells => Assert.Contains(cells, chamber.IsRib));
        var fallen = chamber.FightUntilAPieceFalls(RibsFollowTheirPieces);
        RibsFollowTheirPieces();

        chamber.Fighter.IsDead = true;
        for (var frame = 0; frame < (int)(60f / Step) && !chamber.IsWhole(fallen); frame++)
        {
            chamber.Tick(chamber.Fighter);
            RibsFollowTheirPieces();
        }
        Assert.True(chamber.IsWhole(fallen));
    });

    [Fact]
    public void AChamberSavedBeforeItHadRibsIsFoughtInOnItsOldDeckAndGrowsThemWhenNoFightIsOn() => InChamber(chamber =>
    {
        var ribs = chamber.Pieces.SelectMany(p => p).Where(chamber.IsRib).ToList();
        foreach (var cell in ribs) chamber.Set(cell, 0);
        chamber.Tick(chamber.Fighter);
        for (var frame = 0; frame < (int)(30f / Step) && chamber.Boss.Dormant; frame++) chamber.Tick(chamber.Fighter);
        chamber.Tick(chamber.Fighter);
        // A deck that lacks only its ribs is a whole deck to the fight
        for (var piece = 0; piece < chamber.Pieces.Length; piece++)
            Assert.NotEqual(MagmaBreakStage.Gone, chamber.Boss.Fight!.Breaks.StageOf(piece));

        chamber.Fighter.IsDead = true;
        for (var frame = 0; frame < (int)(60f / Step); frame++) chamber.Tick(chamber.Fighter);
        Assert.True(chamber.Boss.Dormant);
        Assert.All(ribs, cell => Assert.Equal(chamber.Original(cell), chamber.At(cell)));
    });

    [Fact]
    public void APlayersBlockInAFallingPieceDropsAsItsItem() => InChamber(chamber =>
    {
        (int X, int Y, int Z)? own = null;
        var fallen = chamber.FightUntilAPieceFalls(() =>
        {
            if (own != null) return;
            // The player mends a hole in a cracked piece with a block of their own
            for (var piece = 0; piece < chamber.Pieces.Length && own == null; piece++)
            {
                var cell = chamber.Pieces[piece][0];
                if (chamber.At(cell) != Cracking) continue;
                chamber.Set(cell, Cobblestone);
                chamber.Chunks.MarkPlayerPlaced(cell.X, cell.Y, cell.Z);
                own = cell;
            }
        });

        Assert.NotNull(own);
        Assert.Contains(own.Value, chamber.Pieces[fallen]);
        var drop = Assert.Single(chamber.Drops.Drops);
        Assert.Equal(Cobblestone, drop.BlockId);
    });

    [Fact]
    public void WithTheFightOverTheDeckGrowsBackExactlyRoundAPlayersBlockAndAStandingBody() => InChamber(chamber =>
    {
        var fallen = chamber.FightUntilAPieceFalls();
        var cells = chamber.Pieces[fallen];
        var own = cells[0];
        var stood = cells[^1];
        chamber.Set(own, Cobblestone);
        chamber.Chunks.MarkPlayerPlaced(own.X, own.Y, own.Z);
        // The fighter dies; somebody else hangs in the hole, on a chain say, their body in a cell of the piece
        chamber.Fighter.IsDead = true;
        var climber = new StubTarget(StubTarget.EyeAt(new Vector3(stood.X + 0.5f, stood.Y + 0.2f, stood.Z + 0.5f))) { IsDead = true };

        var most = 0;
        var passes = 0;
        bool Mended() => cells.All(c => c == own || c == stood || chamber.At(c) == chamber.Original(c));
        for (var frame = 0; frame < (int)(60f / Step) && !Mended(); frame++)
        {
            var before = cells.Count(c => chamber.At(c) == 0);
            chamber.Tick(chamber.Fighter, climber);
            var grown = before - cells.Count(c => chamber.At(c) == 0);
            most = Math.Max(most, grown);
            if (grown > 0) passes++;
        }

        Assert.True(chamber.Boss.Dormant);
        Assert.True(Mended(), "the deck never grew back");
        // Seen to grow: a few cells at a time, over many passes
        Assert.True(most < cells.Count && passes > 1);
        Assert.Equal(Cobblestone, chamber.At(own));
        Assert.Equal(0, chamber.At(stood));
        for (var piece = 0; piece < chamber.Pieces.Length; piece++)
            if (piece != fallen) Assert.True(chamber.IsWhole(piece));

        // The body moves on: its cell closes too
        climber.Eye += new Vector3(0f, 3f, 0f);
        for (var frame = 0; frame < (int)(5f / Step); frame++) chamber.Tick(chamber.Fighter, climber);
        Assert.Equal(chamber.Original(stood), chamber.At(stood));
    });

    [Fact]
    public void AFightThatBeginsOnABrokenDeckTakesItAsItIsAndAnUnloadedChunkIsLeftForLater() => InChamber(chamber =>
    {
        var fallen = chamber.FightUntilAPieceFalls();
        var other = (fallen + 3) % chamber.Pieces.Length;
        // A save taken now: one piece gone, another frozen in mid-crack
        foreach (var cell in chamber.Pieces[other]) chamber.Set(cell, Cracking);

        chamber.Summon();
        for (var frame = 0; frame < (int)(30f / Step) && chamber.Boss.Dormant; frame++) chamber.Tick(chamber.Fighter);
        chamber.Tick(chamber.Fighter);
        Assert.False(chamber.Boss.Dormant);
        var breaks = chamber.Boss.Fight!.Breaks;
        Assert.Equal(MagmaBreakStage.Gone, breaks.StageOf(fallen));
        Assert.True(chamber.IsGone(fallen), "the fight began and the hole closed under it");
        Assert.True(chamber.IsWhole(other), "a crack frozen by the save was left open");

        // The fighter dies and a chunk of the hole unloads: the rest mends, that part waits for the chunk
        chamber.Fighter.IsDead = true;
        var (x, y, z) = chamber.Pieces[fallen][0];
        var key = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var chunk = chamber.Chunks.Chunks[key];
        Assert.True(chamber.Chunks.Chunks.TryRemove(key, out _));
        for (var frame = 0; frame < (int)(40f / Step); frame++) chamber.Tick(chamber.Fighter);
        chamber.Chunks.Chunks[key] = chunk;
        Assert.Equal(0, chamber.At((x, y, z)));
        for (var frame = 0; frame < (int)(30f / Step); frame++) chamber.Tick(chamber.Fighter);
        Assert.True(chamber.IsWhole(fallen));
    });
}
