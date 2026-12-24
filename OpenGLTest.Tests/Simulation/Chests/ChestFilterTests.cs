using System.Numerics;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Chests;

/// <summary>The magnifying glass: while it is held with a term, the nearby chests holding nothing of that name lose their
/// light and those with a match, out of range or unsearched keep it.</summary>
public sealed class ChestFilterTests
{
    private static readonly (int X, int Y, int Z) With = (4, 4, 4);
    private static readonly (int X, int Y, int Z) Without = (8, 4, 4);
    private static readonly Vector3 Eye = new(6f, 5f, 6f);

    private readonly ChunkManager _manager;
    private readonly ChestManager _chests = new();
    private readonly ChestFilter _filter = new();
    private readonly Inventory _inventory = Inventory.Empty();

    public ChestFilterTests()
    {
        TestContent.EnsureLoaded();
        (_manager, var center) = MeshTestWorld.WalledArea(Vector3.Zero);
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        center.SetBlockRaw(With.X, With.Y, With.Z, chest, 0);
        center.SetBlockRaw(Without.X, Without.Y, Without.Z, chest, 0);
        ChestTransfer.Place(_chests.Open(_manager, With.X, With.Y, With.Z)!, ContentRegistry.RequireItem("flint").Id, 3);
        ChestTransfer.Place(_chests.Open(_manager, Without.X, Without.Y, Without.Z)!, ContentRegistry.RequireItem("coal").Id, 3);
    }

    private void HoldGlass()
    {
        var glass = ContentRegistry.RequireItem("magnifying_glass").Id;
        _inventory.Add(glass);
        Assert.True(_inventory.PickBlock(glass));
    }

    // Long enough for the dark to ease all the way in or out
    private void Settle(ChestManager? chests)
    {
        for (var i = 0; i < 60; i++) _filter.Update(0.05f, _inventory, chests, _manager, Eye);
    }

    [Fact]
    public void ChestsWithoutAMatchGoDarkOnlyWhileTheGlassIsHeld()
    {
        _filter.Search("  FLIN ");
        Settle(_chests);
        Assert.Equal(1f, _filter.LightOf(Without, Eye));

        HoldGlass();
        Settle(_chests);
        Assert.Equal(1f, _filter.LightOf(With, Eye));
        Assert.True(_filter.LightOf(Without, Eye) < 0.5f);
        Assert.Equal(1f, _filter.LightOf(Without, Eye + Vector3.UnitX * (ChestConfig.FilterBlocks + 8f)));
        Assert.True(_filter.IsMatch(With));
        Assert.False(_filter.IsMatch(Without));

        _filter.Search(" ");
        Settle(_chests);
        Assert.Equal(1f, _filter.LightOf(Without, Eye));
        Assert.False(_filter.IsMatch(With));
    }

    [Fact]
    public void AClientDarkensNothingUntilItsServerAnswers()
    {
        HoldGlass();
        _filter.Search("flint");
        Settle(chests: null);
        Assert.Equal(1f, _filter.LightOf(Without, Eye));

        _filter.SetMatches([With]);
        Settle(chests: null);
        Assert.True(_filter.LightOf(Without, Eye) < 0.5f);
        Assert.Equal(1f, _filter.LightOf(With, Eye));
    }
}
