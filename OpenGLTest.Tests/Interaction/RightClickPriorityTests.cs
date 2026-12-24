using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The right-click order: a block the crosshair is on (here a door) claims the click before a held item's timed use
/// (a bandage) starts charging, and the timed use charges when no block claims the click. A held block never places
/// against a block with a right-click activation unless the click is crouched, and still places against any other.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RightClickPriorityTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public RightClickPriorityTests()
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

    // A closed door on the plateau and a bandage in the hand of a hurt player (it never starts at full health), the eye in
    // front of it
    private (int X, int Y, int Z) DoorAndBandage()
    {
        var door = BlockType.Types.Values.First(t => t.UpperHalfId != 0 && t.Openable);
        _world.Load(4, _world.Top, 4);
        Assert.True(_world.Place(door.Id, new Vector3(4, _world.Top, 4), Vector3.UnitY));
        var bandage = ContentRegistry.RequireItem("bandage");
        Assert.True(bandage.UseSeconds > 0f);
        _world.Player.Inventory.Add(bandage.Id);
        Assert.True(_world.Player.Inventory.PickBlock(bandage.Id));
        _world.Player.Status.TakeDamage(1);
        return (4, _world.Top + 1, 4);
    }

    private bool Click(out RightClickOutcome outcome) =>
        _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out outcome, beginTimedUse: true);

    [Fact]
    public void ADoorUnderTheCrosshairOpensInsteadOfStartingTheBandage()
    {
        var (x, y, z) = DoorAndBandage();
        var eye = _world.Player.Context.Eye;
        _world.Player.Aim(eye, Vector3.Normalize(new Vector3(x, y, z) + new Vector3(0.5f, 0.5f, 0.5f) - eye));

        Assert.True(Click(out var outcome));
        Assert.Equal(RightClickOutcome.Station, outcome);
        Assert.True(DoorState.IsOpen(_world.StateAt(x, y, z)));
        Assert.False(_world.World.RightClick.IsUseCharging);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrouchedClickWithABlockInHandPlacesOnAChestInsteadOfOpeningIt(bool sneaking)
    {
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        _world.Load(4, _world.Top, 4);
        Assert.True(_world.Place(chest, new Vector3(4, _world.Top, 4), Vector3.UnitY));
        _world.Player.Inventory.Add(_world.Stone, 4);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));
        var chestTop = new Vector3(4.5f, _world.Top + 1.9f, 4.5f);
        _world.Player.Aim(_world.Player.Context.Eye, Vector3.Normalize(chestTop - _world.Player.Context.Eye));
        // Aim copies the player's sneaking flag from its last movement; this click is crouched or not
        _world.Player.Context.RemoteSneaking = sneaking;

        Assert.True(Click(out var outcome));
        Assert.Equal(sneaking ? RightClickOutcome.Place : RightClickOutcome.Container, outcome);
        Assert.Equal(sneaking, _world.IdAt(4, _world.Top + 2, 4) == _world.Stone);
        Assert.Equal(chest, _world.IdAt(4, _world.Top + 1, 4));
    }

    // An empty anvil (a work station, which takes nothing back when it holds nothing) on the plateau, stone in hand,
    // the eye aimed at the anvil's body
    private (int X, int Y, int Z) EmptyAnvilAndStone()
    {
        var anvil = ContentRegistry.RequireBlock("anvil");
        Assert.True(BlockActivation.HasRightClickActivation(anvil.Id));
        _world.Load(4, _world.Top, 4);
        _world.Set(4, _world.Top + 1, 4, anvil.Id);
        _world.Player.Inventory.Add(_world.Stone, 4);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));
        var eye = _world.Player.Context.Eye;
        _world.Player.Aim(eye, Vector3.Normalize(new Vector3(4.5f, _world.Top + 1.25f, 4.5f) - eye));
        return (4, _world.Top + 1, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABlockInHandIsSpentOnAStationThatRefusesItAndPlacesOnlyWhenCrouched(bool sneaking)
    {
        var (x, y, z) = EmptyAnvilAndStone();
        var before = _world.Player.Inventory.CountFor(_world.Stone);
        _world.Player.Context.RemoteSneaking = sneaking;

        Assert.True(Click(out var outcome));
        Assert.Equal(sneaking ? RightClickOutcome.Place : RightClickOutcome.Spent, outcome);
        // A crouched click puts the stone against the anvil face it aimed at
        var beside = new Vector3(x, y, z) + _world.World.Placer.LastPlaceNormal;
        Assert.Equal(sneaking, _world.IdAt((int)beside.X, (int)beside.Y, (int)beside.Z) == _world.Stone);
        Assert.Equal(sneaking ? before - 1 : before, _world.Player.Inventory.CountFor(_world.Stone));
    }

    [Fact]
    public void ABlockInHandOpensADoorInsteadOfPlacingAgainstIt()
    {
        var (x, y, z) = DoorAndBandage();
        _world.Player.Inventory.Add(_world.Stone, 4);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));
        var eye = _world.Player.Context.Eye;
        _world.Player.Aim(eye, Vector3.Normalize(new Vector3(x, y, z) + new Vector3(0.5f, 0.5f, 0.5f) - eye));

        Assert.True(Click(out var outcome));
        Assert.Equal(RightClickOutcome.Station, outcome);
        Assert.True(DoorState.IsOpen(_world.StateAt(x, y, z)));
        Assert.Equal(4, _world.Player.Inventory.CountFor(_world.Stone));
    }

    [Fact]
    public void ABlockInHandStillPlacesAgainstABlockWithNoActivation()
    {
        _world.Load(4, _world.Top, 4);
        Assert.False(BlockActivation.HasRightClickActivation(_world.IdAt(4, _world.Top, 4)));
        _world.Player.Inventory.Add(_world.Stone, 4);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));
        var eye = _world.Player.Context.Eye;
        _world.Player.Aim(eye, Vector3.Normalize(new Vector3(4.5f, _world.Top + 0.99f, 4.5f) - eye));

        Assert.True(Click(out var outcome));
        Assert.Equal(RightClickOutcome.Place, outcome);
        Assert.Equal(_world.Stone, _world.IdAt(4, _world.Top + 1, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickOnEitherHalfOfAWorkbenchOpensItAndACrouchedOnePlaces(bool sneaking)
    {
        var bench = ContentRegistry.RequireBlock("workbench").Id;
        _world.Load(4, _world.Top, 4);
        Assert.True(_world.Place(bench, new Vector3(4, _world.Top, 4), Vector3.UnitY));
        var halves = (from x in Enumerable.Range(2, 5)
                      from z in Enumerable.Range(2, 5)
                      where ContentRegistry.IsCraftingStation(_world.IdAt(x, _world.Top + 1, z))
                      select new Vector3(x, _world.Top + 1, z)).ToArray();
        Assert.Equal(2, halves.Length);
        _world.Player.Inventory.Add(_world.Stone, 4);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));

        foreach (var half in halves)
        {
            var held = _world.Player.Inventory.CountFor(_world.Stone);
            // Straight down onto its top, where a stone fits
            var eye = half + new Vector3(0.5f, 3f, 0.5f);
            _world.Player.Aim(eye, -Vector3.UnitY);
            // Aim copies the player's sneaking flag from its last movement; this click is crouched or not
            _world.Player.Context.RemoteSneaking = sneaking;
            Click(out var outcome);
            Assert.Equal(sneaking, outcome != RightClickOutcome.Workbench);
            Assert.Equal(sneaking ? held - 1 : held, _world.Player.Inventory.CountFor(_world.Stone));
        }
    }

    [Fact]
    public void WithNoBlockToClaimItTheBandageStartsCharging()
    {
        DoorAndBandage();
        _world.Player.Aim(_world.Player.Context.Eye, Vector3.UnitY);

        Assert.True(Click(out var outcome));
        Assert.Equal(RightClickOutcome.UseCharge, outcome);
        Assert.True(_world.World.RightClick.IsUseCharging);
    }
}
