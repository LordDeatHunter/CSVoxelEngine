using System.Linq;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Charcoal;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Charcoal;

/// <summary>
/// The covered log pile that smolders into charcoal: it lights only when covered but for the gap it is lit through (a
/// bare stack, one with two gaps or one past the size limit never does), a covered pile chars every log into a charred
/// log that crumbles into charcoal, a cover left or dug open lets it burn so the uncharred share falls to ash, it keeps its
/// progress through a save, and a pile in an unloaded chunk freezes.
/// </summary>
public sealed class CharcoalPileTests
{
    public CharcoalPileTests() => TestContent.EnsureLoaded();

    private static ushort Log => ContentRegistry.RequireBlock("oak_log").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;
    private static ushort Charred => ContentRegistry.RequireBlock("charcoal_heap").Id;
    private static ushort Ash => ContentRegistry.RequireBlock("ash").Id;

    // The 2x2x2 stack of logs at (5..6, 2..3, 5..6), lit at its lower north-west log
    private static readonly (int X, int Y, int Z) Lit = (5, 2, 5);
    private static readonly (int X, int Y, int Z) Gap = (4, 2, 5);

    private static (int X, int Y, int Z)[] Logs =>
        [.. from x in new[] { 5, 6 } from y in new[] { 2, 3 } from z in new[] { 5, 6 } select (x, y, z)];

    // A stack of logs on a dirt floor, every face covered in dirt but for the gap beside the lit log (left open, or
    // the second gap too when asked)
    private static ChunkManager Pile(bool cover = true, bool secondGap = false)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        foreach (var (x, y, z) in Logs) chunk.SetBlockRaw(x, y, z, Log, WoodState.Detached);
        if (!cover) return manager;
        for (var x = 4; x <= 7; x++)
        for (var y = 1; y <= 4; y++)
        for (var z = 4; z <= 7; z++)
            if (!Logs.Contains((x, y, z)))
                chunk.SetBlockRaw(x, y, z, Dirt, 0);
        chunk.SetBlockRaw(Gap.X, Gap.Y, Gap.Z, 0, 0);
        if (secondGap) chunk.SetBlockRaw(7, 3, 6, 0, 0);
        return manager;
    }

    private static void Close(ChunkManager manager) => manager.ChunkAt(Gap.X, Gap.Y, Gap.Z)!.SetBlockRaw(Gap.X, Gap.Y, Gap.Z, Dirt, 0);

    private static void Run(CharcoalPileManager piles, ChunkManager manager, DropManager drops, float seconds)
    {
        for (var t = 0f; t < seconds; t += 0.25f)
            piles.Update(0.25f, manager, drops, new FluidManager(), new LeafDecayManager(), new FallingBlockManager());
    }

    [Fact]
    public void APileLightsOnlyWhenCoveredButForTheGapItIsLitThrough()
    {
        var piles = new CharcoalPileManager();
        Assert.False(piles.CanIgnite(Pile(cover: false), Lit));
        Assert.False(piles.CanIgnite(Pile(secondGap: true), Lit));
        var manager = Pile();
        Assert.False(piles.CanIgnite(manager, (Gap.X, Gap.Y - 1, Gap.Z)));
        Assert.True(piles.CanIgnite(manager, Lit));
        Assert.True(piles.Ignite(manager, Lit));
        Assert.Equal(Logs.Length, piles.PileOf(Lit)!.Logs.Count);
        // Lit once: every log of it is spoken for
        Assert.False(piles.CanIgnite(manager, (6, 3, 6)));
    }

    [Fact]
    public void ATreesBranchesAndTwigsAreNoPileLogs()
    {
        var manager = Pile();
        // The same covered stack, its logs a tree's thin wood rather than whole logs
        foreach (var (x, y, z) in Logs)
            manager.ChunkAt(x, y, z)!.SetBlockRaw(x, y, z, Log, WoodState.Encode(WoodState.FullCube - 4, 4, false));
        Assert.False(new CharcoalPileManager().CanIgnite(manager, Lit));
    }

    [Fact]
    public void AStackPastTheSizeLimitNeverLights()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        var placed = 0;
        for (var x = 1; x <= 14 && placed <= CharcoalConfig.MaxLogs; x++)
        for (var z = 1; z <= 14 && placed <= CharcoalConfig.MaxLogs; z++, placed++)
            chunk.SetBlockRaw(x, 2, z, Log, WoodState.Detached);
        // Sealed all round, so only the size refuses it
        for (var x = 0; x <= 15; x++)
        for (var z = 0; z <= 15; z++)
        for (var y = 1; y <= 3; y++)
            if (y != 2 || manager.GetBlockGlobal(x, 2, z) != Log)
                chunk.SetBlockRaw(x, y, z, Dirt, 0);
        Assert.False(new CharcoalPileManager().CanIgnite(manager, (1, 2, 1)));
    }

    [Fact]
    public void ACoveredPileCharsEveryLogIntoACharredLogThatCrumblesIntoCharcoal()
    {
        var manager = Pile();
        var piles = new CharcoalPileManager();
        Assert.True(piles.Ignite(manager, Lit));
        Close(manager);
        var drops = new DropManager();
        var total = piles.PileOf(Lit)!.TotalSeconds;

        Run(piles, manager, drops, total * 0.5f);
        Assert.Equal(Log, manager.GetBlockGlobal(Lit.X, Lit.Y, Lit.Z));
        Run(piles, manager, drops, total * 0.5f + 1f);
        Assert.Empty(piles.Piles);
        Assert.All(Logs, c => Assert.Equal(Charred, manager.GetBlockGlobal(c.X, c.Y, c.Z)));
        Assert.Contains(ContentRegistry.LootTables["charcoal_heap"].AllEntries(),
            e => e.Item == ContentRegistry.RequireItem("charcoal").Id);
    }

    [Fact]
    public void AnOpenedCoverLetsItBurnAndWhatHadNotCharredFallsToAsh()
    {
        var manager = Pile();
        var piles = new CharcoalPileManager();
        Assert.True(piles.Ignite(manager, Lit));
        Close(manager);
        var drops = new DropManager();
        var pile = piles.PileOf(Lit)!;
        Run(piles, manager, drops, pile.TotalSeconds * 0.5f);

        // Dug open halfway: it says so, then catches fire after the grace and burns out
        manager.ChunkAt(7, 3, 6)!.SetBlockRaw(7, 3, 6, 0, 0);
        Run(piles, manager, drops, 1f);
        Assert.True(pile.Open);
        Assert.Equal(CharcoalPilePhase.Smoldering, pile.Phase);
        Run(piles, manager, drops, CharcoalConfig.OpenGraceSeconds);
        Assert.Equal(CharcoalPilePhase.Burning, pile.Phase);
        Run(piles, manager, drops, CharcoalConfig.BurnSeconds + 1f);
        Assert.Empty(piles.Piles);

        var charred = Logs.Count(c => manager.GetBlockGlobal(c.X, c.Y, c.Z) == Charred);
        var ash = Logs.Count(c => manager.GetBlockGlobal(c.X, c.Y, c.Z) == Ash);
        Assert.Equal(Logs.Length, charred + ash);
        Assert.InRange(charred, 1, Logs.Length - 1);
        // The fire chars outward from where it was lit
        Assert.Equal(Charred, manager.GetBlockGlobal(Lit.X, Lit.Y, Lit.Z));
    }

    [Fact]
    public void APileOpenedOnceItCharredThroughFallsInToCharcoal()
    {
        var pile = new CharcoalPile { TotalSeconds = 10f };
        Assert.False(CharcoalPileManager.Advance(pile, open: false, 9.9f));
        Assert.True(CharcoalPileManager.Advance(pile, open: false, 0.1f));
        var opened = new CharcoalPile { TotalSeconds = 10f, Progress = 10f };
        Assert.True(CharcoalPileManager.Advance(opened, open: true, 0.1f));
        Assert.Equal(CharcoalPilePhase.Smoldering, opened.Phase);
        opened.Add((0, 0, 0));
        Assert.Equal(1, CharcoalPileManager.CharcoalCount(opened));
    }

    [Fact]
    public void APileNeverClosedBurnsToAshAfterTheGrace()
    {
        var manager = Pile();
        var piles = new CharcoalPileManager();
        Assert.True(piles.Ignite(manager, Lit));
        Run(piles, manager, new DropManager(), CharcoalConfig.OpenGraceSeconds + CharcoalConfig.BurnSeconds + 2f);
        Assert.Empty(piles.Piles);
        Assert.All(Logs, c => Assert.Equal(Ash, manager.GetBlockGlobal(c.X, c.Y, c.Z)));
    }

    [Fact]
    public void APileKeepsItsProgressThroughASave()
    {
        var manager = Pile();
        var piles = new CharcoalPileManager();
        Assert.True(piles.Ignite(manager, Lit));
        Close(manager);
        var drops = new DropManager();
        var total = piles.PileOf(Lit)!.TotalSeconds;
        Run(piles, manager, drops, total * 0.6f);

        var restored = new CharcoalPileManager();
        Assert.Equal(0, restored.Restore(piles.Capture()));
        var pile = restored.PileOf(Lit)!;
        Assert.Equal(piles.PileOf(Lit)!.Progress, pile.Progress);
        Assert.Equal(Logs.Length, pile.Logs.Count);
        Assert.Equal(Lit, pile.Logs[0]);

        Run(restored, manager, drops, total * 0.4f + 1f);
        Assert.Empty(restored.Piles);
        Assert.All(Logs, c => Assert.Equal(Charred, manager.GetBlockGlobal(c.X, c.Y, c.Z)));
    }

    [Fact]
    public void APileInAnUnloadedChunkFreezes()
    {
        var manager = Pile();
        var piles = new CharcoalPileManager();
        Assert.True(piles.Ignite(manager, Lit));
        Close(manager);
        var pile = piles.PileOf(Lit)!;
        Run(piles, manager, new DropManager(), 5f);
        var before = pile.Progress;
        manager.Chunks.TryRemove(System.Numerics.Vector3.Zero, out _);
        Run(piles, manager, new DropManager(), pile.TotalSeconds + CharcoalConfig.OpenGraceSeconds * 2f);
        Assert.Equal(before, pile.Progress);
        Assert.Single(piles.Piles);
    }
}
