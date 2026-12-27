using System.Linq;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Charcoal;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Charcoal;

/// <summary>The covered log pile that smolders into charcoal.</summary>
public sealed class CharcoalPileTests
{
    public CharcoalPileTests() => TestContent.EnsureLoaded();

    private static ushort Log => ContentRegistry.RequireBlock("oak_log").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;
    private static ushort Charred => ContentRegistry.RequireBlock("charcoal_heap").Id;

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
}
