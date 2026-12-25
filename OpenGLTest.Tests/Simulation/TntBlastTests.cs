using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// TNT as a mining tool: it is crafted at the workbench from black powder, a hand-lit fuse outlasts a chained one, a
/// blast primes the TNT it reaches so blasts chain, and a blast through natural rock scatters most of what it breaks
/// (ore is still best dug by hand) while a player's own build always drops.
/// </summary>
public sealed class TntBlastTests
{
    public TntBlastTests() => TestContent.EnsureLoaded();

    private static ushort Tnt => ContentRegistry.RequireBlock("tnt").Id;

    private static void Tick(TntManager tnt, ChunkManager manager, DropManager drops, float seconds)
    {
        for (var t = 0f; t < seconds; t += 0.05f)
            tnt.Update(0.05f, manager, drops, new FluidManager(), new FallingBlockManager());
    }

    [Fact]
    public void TntIsCraftedAtTheWorkbenchFromBlackPowder()
    {
        var recipe = ContentRegistry.RecipeForResult(Tnt);
        Assert.NotNull(recipe);
        Assert.True(recipe.NeedsStation);
        Assert.Equal("workbench", BlockType.ById[recipe.StationId]!.Name);
        Assert.Contains(recipe.Ingredients, i => i.AcceptedIds.Contains(ContentRegistry.RequireItem("black_powder").Id));
        Assert.Equal(BlockBreakAction.PrimeTnt, BlockType.ById[Tnt]!.OnBreak);
    }

    [Fact]
    public void ABlastPrimesTheTntItReachesAndThatOneGoesOffToo()
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        center.SetBlockRaw(10, 8, 8, Tnt, 0);
        var tnt = new TntManager(new Random(1));
        var drops = new DropManager();
        tnt.Spawn(new Vector3(8, 8, 8), Tnt, 0f);

        tnt.Update(1e-4f, manager, drops, new FluidManager(), new FallingBlockManager());
        Assert.Single(tnt.Blasts);
        Assert.Equal(BlockType.Air, manager.GetBlockGlobal(10, 8, 8));
        Assert.Single(tnt.Primed);
        // A chained cube is never dropped as an item: it burns
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == Tnt);

        var blasts = 0;
        for (var t = 0f; t < TntManager.ChainFuseSeconds * 2f; t += 0.05f)
        {
            tnt.Update(0.05f, manager, drops, new FluidManager(), new FallingBlockManager());
            blasts += tnt.Blasts.Count;
        }
        Assert.Equal(1, blasts);
        Assert.Empty(tnt.Primed);
    }

    [Fact]
    public void AHandLitFuseBurnsLongerThanAChainedOne()
    {
        Assert.True(TntManager.PlayerFuseSeconds > TntManager.ChainFuseSeconds);
        var tnt = new TntManager();
        var (manager, _) = MeshTestWorld.WalledArea();
        tnt.Spawn(new Vector3(8, 8, 8), Tnt, TntManager.PlayerFuseSeconds);
        Tick(tnt, manager, new DropManager(), TntManager.ChainFuseSeconds * 1.5f);
        Assert.Single(tnt.Primed);
    }

    [Fact]
    public void ABlastThroughRockScattersMostOfItButAPlayersBuildAlwaysDrops()
    {
        var ore = ContentRegistry.RequireBlock("coal_ore").Id;
        var planks = ContentRegistry.RequireBlock("oak_planks").Id;

        // Natural ore all round the blast (mined, each block drops its ore): far fewer drops than blocks broken
        var (manager, center) = MeshTestWorld.WalledArea();
        var cleared = 0;
        for (var x = 6; x <= 10; x++)
        for (var y = 6; y <= 10; y++)
        for (var z = 6; z <= 10; z++)
        {
            if ((x, y, z) == (8, 8, 8)) continue;
            center.SetBlockRaw(x, y, z, ore, 0);
            cleared++;
        }
        var tnt = new TntManager(new Random(7));
        var drops = new DropManager();
        tnt.Spawn(new Vector3(8, 8, 8), Tnt, 0f);
        tnt.Update(1e-4f, manager, drops, new FluidManager(), new FallingBlockManager());
        Assert.NotEmpty(ContentRegistry.LootTables["coal_ore"].AllEntries());
        Assert.True(drops.Drops.ItemIds().Count() < cleared / 2, $"{drops.Drops.ItemIds().Count()} drops from {cleared} ore blocks");

        // The same blast through a player's planks: every plank comes back
        (manager, center) = MeshTestWorld.WalledArea();
        for (var x = 7; x <= 9; x++)
        {
            center.SetBlockRaw(x, 9, 8, planks, 0);
            manager.MarkPlayerPlaced(x, 9, 8);
        }
        drops = new DropManager();
        tnt.Spawn(new Vector3(8, 8, 8), Tnt, 0f);
        tnt.Update(1e-4f, manager, drops, new FluidManager(), new FallingBlockManager());
        Assert.Equal(3, drops.Drops.CountOf(planks));
        Assert.False(manager.IsPlayerPlaced(8, 9, 8));
    }
}
