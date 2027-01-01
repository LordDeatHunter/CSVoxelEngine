using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The crucible's right-clicks through the real chain: pouring into a mold under the crosshair, lifting a standing
/// crucible straight into the hand, and which surfaces may carry one.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CrucibleInteractionTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public CrucibleInteractionTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // What the fired crucible holds, filled to the brim
    private static int Full => ContentRegistry.RequireItem("crucible").CrucibleCapacityMl;

    private static byte Copper => ContentRegistry.MoltenMaterialByName("copper")!.Id;

    private bool Click(Vector3 aimAt, out RightClickOutcome outcome)
    {
        var eye = _world.Player.Context.Eye;
        _world.Player.Aim(eye, Vector3.Normalize(aimAt - eye));
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out outcome);
    }

    private (int X, int Y, int Z) Stand => (8, _world.Top + 1, 8);

    private void StandCrucibleAt(int x, int y, int z, int moltenMl)
    {
        var stack = new ItemStack(0, ContentRegistry.RequireItem("crucible").Id);
        stack.Set(new CrucibleComponent(Copper, moltenMl, 0));
        _world.Set(x, y, z, ContentRegistry.RequireItem("crucible").StandsAsId);
        _world.World.Stations.StandingCrucibles.Place((x, y, z), stack);
    }

    [Fact]
    public void LiftingAStandingCrucibleKeepsItsMetalAndPutsItInTheHand()
    {
        _world.Load(8, _world.Top, 8);
        var (x, y, z) = Stand;
        StandCrucibleAt(x, y, z, Full);

        Assert.True(Click(new Vector3(x + 0.5f, y + 0.25f, z + 0.5f), out _));

        var inventory = _world.Player.Inventory;
        Assert.IsType<CrucibleItem>(inventory.HeldItem);
        Assert.Equal(Full, inventory.GetToolStack(inventory.SelectedToolInstance)!.Get<CrucibleComponent>().MoltenMl);
        Assert.Equal(0, _world.IdAt(x, y, z));
    }
}
