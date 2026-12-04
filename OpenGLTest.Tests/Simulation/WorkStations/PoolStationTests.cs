using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.WorkStations;
using Xunit;

namespace VoxelEngine.Tests.Simulation.WorkStations;

/// <summary>
/// The pool station's rules (the potter's table): its stack is a pool of one material its list prices every recipe of
/// its folder in, whatever the pool holds. Working a pick takes exactly its cost and makes its result, a pick the pool
/// cannot pay for is refused until it can, the pick stays picked once made, and a result of its recipes put back on it
/// returns its cost to the pool, which never passes its cap.
/// </summary>
public sealed class PoolStationTests
{
    public PoolStationTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(4, 2, 4);

    private static BlockType PoolBlock => BlockType.Types.Values.First(b => b.WorkStation is { Pool: true });

    private static WorkRecipe[] PoolRecipes =>
        ContentRegistry.WorkRecipes.Where(r => r.Station == PoolBlock.WorkStation!.Recipes).ToArray();

    // The pool's one material: every recipe of a pool folder takes the same input
    private static ushort Material => PoolRecipes[0].InputId;

    private static (WorkStationManager Stations, WorkStationManager.State State) Pool(int filled)
    {
        var stations = new WorkStationManager();
        stations.Ensure(Cell, PoolBlock.Id);
        for (var i = 0; i < filled; i++)
            Assert.True(stations.TryStack(Cell, Material));
        return (stations, stations.StateAt((int)Cell.X, (int)Cell.Y, (int)Cell.Z)!);
    }

    // Lands the recipe's hits with no gap between them, returning the last one
    private static WorkHit WorkThrough(WorkStationManager stations, WorkRecipe recipe)
    {
        var hit = default(WorkHit);
        for (var i = 0; i < recipe.Hits; i++)
            hit = stations.TryHit(Cell, 0f, 0f);
        return hit;
    }

    [Fact]
    public void ItsListOffersEveryRecipeOfItsFolderEvenEmpty()
    {
        var (_, empty) = Pool(0);
        Assert.NotEmpty(PoolRecipes);
        Assert.Equal(PoolRecipes, empty.OfferedHere);
        var (_, full) = Pool(WorkStationManager.CapOf(empty, Material));
        Assert.Equal(PoolRecipes, full.OfferedHere);
    }

    [Fact]
    public void APieceItMakesPutBackOnItReturnsExactlyItsRecipesCost()
    {
        foreach (var recipe in PoolRecipes)
        {
            var (stations, state) = Pool(0);
            Assert.True(stations.TryReclaim(Cell, recipe.ResultId), recipe.Name);
            Assert.Equal((recipe.InputId, recipe.InputCount), (state.InputId, state.InputCount));
        }
    }

    [Fact]
    public void OnlyItsOwnPiecesGoBackAndNeverPastTheCap()
    {
        var recipe = PoolRecipes.First();
        var (stations, state) = Pool(0);
        Assert.False(stations.TryReclaim(Cell, Material));
        Assert.False(stations.TryReclaim(Cell, ContentRegistry.WorkRecipes.First(r => r.Station != recipe.Station).ResultId));

        var cap = WorkStationManager.CapOf(state, Material);
        while (state.InputCount + recipe.InputCount <= cap)
            Assert.True(stations.TryReclaim(Cell, recipe.ResultId));
        var before = state.InputCount;
        Assert.False(stations.TryReclaim(Cell, recipe.ResultId));
        Assert.Equal(before, state.InputCount);

        // A station without a pool takes nothing back as its cost
        var anvils = new WorkStationManager();
        var anvil = BlockType.Types.Values.First(b => b.WorkStation is { Pool: false } profile
                                                      && ContentRegistry.WorkRecipes.Any(r => r.Station == profile.Recipes));
        anvils.Ensure(Cell, anvil.Id);
        var made = ContentRegistry.WorkRecipes.First(r => r.Station == anvil.WorkStation!.Recipes);
        Assert.False(anvils.TryReclaim(Cell, made.ResultId));
    }

    [Fact]
    public void WorkingAPickTakesExactlyItsCostMakesItsPieceAndKeepsItPicked()
    {
        foreach (var recipe in PoolRecipes)
        {
            const int spare = 2;
            var (stations, state) = Pool(recipe.InputCount + spare);
            Assert.True(stations.TrySelect(Cell, recipe.ResultId));

            var last = WorkThrough(stations, recipe);
            Assert.Equal(WorkHitKind.Finished, last.Kind);
            Assert.Equal((recipe.ResultId, recipe.ResultCount), (last.ResultId, last.ResultCount));
            Assert.Equal(spare, state.InputCount);
            Assert.Equal((recipe.ResultId, 0), (state.SelectedResultId, state.Hits));
        }
    }

    [Fact]
    public void APickThePoolCannotPayForIsRefusedUntilMoreClayCovers()
    {
        var recipe = PoolRecipes.First(r => r.InputCount > 1);
        var (stations, state) = Pool(recipe.InputCount - 1);

        // It can be picked from the list, but no hit lands on it
        Assert.True(stations.TrySelect(Cell, recipe.ResultId));
        Assert.Null(state.Workable);
        Assert.Equal(WorkHitKind.Refused, stations.TryHit(Cell, 0f, 0f).Kind);
        Assert.Equal(0, state.Hits);

        Assert.True(stations.TryStack(Cell, Material));
        Assert.Same(recipe, state.Workable);
        Assert.NotEqual(WorkHitKind.Refused, stations.TryHit(Cell, 0f, 0f).Kind);
    }

    [Fact]
    public void TakingThePoolBackLeavesThePickWaitingForClay()
    {
        var recipe = PoolRecipes.First();
        var (stations, state) = Pool(recipe.InputCount);
        Assert.True(stations.TrySelect(Cell, recipe.ResultId));
        Assert.True(stations.TryTake(Cell, all: true, out var item, out var count));
        Assert.Equal((Material, recipe.InputCount), (item, count));
        Assert.Equal(recipe.ResultId, state.SelectedResultId);
        Assert.Null(state.Workable);
    }

    [Fact]
    public void APoolAndAPickItCannotPayForSurviveASaveAndTheWire()
    {
        var recipe = PoolRecipes.First(r => r.InputCount > 1);
        var (stations, _) = Pool(recipe.InputCount - 1);
        Assert.True(stations.TrySelect(Cell, recipe.ResultId));

        var saved = new WorkStationManager();
        Assert.Equal(0, saved.Restore(stations.Capture()));
        var restored = saved.StateAt((int)Cell.X, (int)Cell.Y, (int)Cell.Z)!;
        Assert.Equal((recipe.InputCount - 1, recipe.ResultId), (restored.InputCount, restored.SelectedResultId));

        using var writer = new PacketWriter(NetMessage.StationState);
        stations.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var mirror = new WorkStationManager();
        mirror.ReadNet(reader);
        var mirrored = mirror.StateAt((int)Cell.X, (int)Cell.Y, (int)Cell.Z)!;
        Assert.Equal((recipe.InputCount - 1, recipe.ResultId), (mirrored.InputCount, mirrored.SelectedResultId));
    }
}
