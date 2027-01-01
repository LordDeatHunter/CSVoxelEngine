using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Tests.Items;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The ember shard as a fire starter, through the real right-click chain: whatever the roll it lights what it is struck
/// on and spends exactly one of the stack, a click with nothing to light spends nothing, and on a kiln, which also burns
/// it, a plain click loads only a cold empty hearth and strikes any other while a crouched one always loads.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EmberShardTests : IDisposable
{
    private const int Stack = 5;

    private readonly SupportTestWorld _world;

    public EmberShardTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _world.Load(4, _world.Top + 1, 4);
        // The worst roll there is: anything short of a certain spark misses on it
        _world.World.UseRoll = static () => MathF.BitDecrement(1f);
        _world.Player.Inventory.Add(Shard.Id, Stack);
        Assert.True(_world.Player.Inventory.PickBlock(Shard.Id));
    }

    public void Dispose() => _world.Dispose();

    private static Item Shard => ContentRegistry.RequireItem("ember_shard");
    private static BlockType Pile => ContentRegistry.RequireBlock("branch_pile");

    private int Left => _world.Player.Inventory.CountFor(Shard.Id);

    private (int X, int Y, int Z) Cell => (4, _world.Top + 1, 4);

    private void Put(ushort id, byte state = 0) => _world.Set(Cell.X, Cell.Y, Cell.Z, id, state);

    // A finished click, as a completed hold runs it, aimed low into the test cell
    private bool Click(bool sneaking = false)
    {
        var eye = _world.Player.Context.Eye;
        var target = new Vector3(Cell.X + 0.5f, Cell.Y + 0.1f, Cell.Z + 0.5f);
        _world.Player.Aim(eye, Vector3.Normalize(target - eye));
        _world.Player.Context.RemoteSneaking = sneaking;
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out _);
    }

    private KilnManager.KilnState BuildKiln()
    {
        var kiln = ContentRegistry.RequireBlock("mud_brick_kiln");
        // The corner nearest the player is the test cell
        var anchor = new Vector3(Cell.X, Cell.Y, Cell.Z) - new Vector3(kiln.CubeSize() - 1, 0, kiln.CubeSize() - 1);
        foreach (var (dx, dy, dz) in CubeCells.Offsets(kiln.CubeSize()))
            _world.Set((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz, kiln.CubeSource());
        Assert.True(_world.World.Edits.TryConvertMultiblock(new Vector3(Cell.X, Cell.Y, Cell.Z), Vector3.UnitZ,
            kiln, -Vector3.UnitZ));
        return _world.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
    }

    [Fact]
    public void OneShardAlwaysLightsAFullPileAndTheNextClickSpendsNothing()
    {
        Put(Pile.Id, (byte)Pile.StackMax);
        Assert.True(Click());
        Assert.Contains(new Vector3(Cell.X, Cell.Y, Cell.Z), _world.World.Stations.Campfires.LitCells);
        Assert.Equal(Stack - 1, Left);

        Click();
        Assert.Equal(Stack - 1, Left);
    }

    [Fact]
    public void AnUnfinishedPileOrPlainGroundTakesOnlyAFlameThatSpendsNothing()
    {
        Put(Pile.Id, (byte)(Pile.StackMax - 1));
        Click();
        Put(_world.Stone);
        Click();
        Assert.Empty(_world.World.Stations.Campfires.LitCells);
        // What does not burn carries a small flame on the struck face, never a fire of its own
        Assert.False(_world.World.Fires.IsBurning(Cell.X, Cell.Y, Cell.Z));
        Assert.Equal(Stack, Left);
    }

    [Fact]
    public void WoodCatchesFireForOneShard()
    {
        Put(ContentRegistry.RequireBlock("oak_planks").Id);
        Assert.True(Click());
        Assert.True(_world.World.Fires.IsBurning(Cell.X, Cell.Y, Cell.Z));
        Assert.Equal(Stack - 1, Left);
    }

    [Fact]
    public void ADryExplosiveLightsForOneShardAndAWetOneCostsNothing()
    {
        Put(TestExplosives.Block);
        _world.Set(Cell.X - 1, Cell.Y, Cell.Z, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        Assert.False(Click());
        Assert.Empty(_world.World.Explosions.Primed);
        Assert.Equal(Stack, Left);

        _world.Set(Cell.X - 1, Cell.Y, Cell.Z, BlockType.Air);
        Assert.True(Click());
        Assert.Single(_world.World.Explosions.Primed);
        Assert.Equal(Stack - 1, Left);
    }

    [Fact]
    public void BreakingAnExplosiveByHandLightsNothingAndGivesItBack()
    {
        Put(TestExplosives.Block);
        _world.Break(Cell.X, Cell.Y, Cell.Z);
        Assert.Empty(_world.World.Explosions.Primed);
        Assert.Equal(1, _world.World.Drops.CountOf(TestExplosives.Block));
    }

    [Fact]
    public void PlainClicksLoadAnEmptyKilnThenLightItAndNeverFeedTheFire()
    {
        var kiln = BuildKiln();
        Assert.True(Click());
        Assert.Equal((1, false), (kiln.Fuel, kiln.Lit));
        Assert.Equal(Stack - 1, Left);

        // The strike's own shard is spent on top of the unit of fuel lighting always burns
        Assert.True(Click());
        Assert.Equal((0, true), (kiln.Fuel, kiln.Lit));
        Assert.Equal(Stack - 2, Left);

        // The button still held past the strike
        Click();
        Assert.Equal(0, kiln.Fuel);
        Assert.Equal(Stack - 2, Left);
    }

    [Fact]
    public void CrouchedClicksLoadShardsIntoAKilnThatCouldBeLitAndIntoALitOne()
    {
        var kiln = BuildKiln();
        Assert.True(Click(sneaking: true));
        Assert.True(Click(sneaking: true));
        Assert.Equal((2, false), (kiln.Fuel, kiln.Lit));

        Assert.True(Click());
        Assert.True(Click(sneaking: true));
        Assert.Equal((2, true), (kiln.Fuel, kiln.Lit));
        Assert.Equal(Stack - 4, Left);
    }

    [Fact]
    public void AShardLightsAKilnHoldingAnotherFuel()
    {
        var kiln = BuildKiln();
        var anchor = new Vector3(Cell.X - 1, Cell.Y, Cell.Z - 1);
        Assert.True(_world.World.Stations.Kilns.TryAddFuel(anchor, ContentRegistry.RequireItem("coal")));
        Assert.True(Click());
        Assert.True(kiln.Lit);
        Assert.Equal(Stack - 1, Left);
    }

    // The local player at the test cell with this many shards in hand, the button already down
    private void HoldAsLocalPlayer(int shards)
    {
        var world = _world.World;
        world.Inventory.Add(Shard.Id, shards);
        Assert.True(world.Inventory.PickBlock(Shard.Id));
        world.Camera.TestTeleport(new Vector3(Cell.X + 0.5f, Cell.Y + 0.5f, Cell.Z + 3f), yaw: -90f, pitch: 0f);
        // Survival, whatever mode the camera starts in: creative spends nothing
        world.Camera.SetModes(creative: false, flying: false);
        world.RightClick.SetUseHeld(true);
        Assert.False(world.RightClick.IsHoldSpent);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void LightingAKilnWithTheLastShardEndsTheHoldSoTheBareHandTakesNothing(int shards, bool spent)
    {
        var kiln = BuildKiln();
        Assert.True(_world.World.Stations.Kilns.TryAddFuel(new Vector3(Cell.X - 1, Cell.Y, Cell.Z - 1), ContentRegistry.RequireItem("coal")));
        HoldAsLocalPlayer(shards);
        var click = _world.World.RightClick;
        Assert.True(click.TryUseOrBeginCharge(World.InteractionReach, out var outcome));
        Assert.Equal(RightClickOutcome.UseCharge, outcome);
        Assert.False(kiln.Lit);

        click.UpdateUseCharge(Shard.UseSeconds);
        Assert.True(kiln.Lit);
        Assert.Equal(shards - 1, _world.World.Inventory.CountFor(Shard.Id));
        Assert.Equal(spent, click.IsHoldSpent);
        click.SetUseHeld(false);
        Assert.False(click.IsHoldSpent);
    }

    [Fact]
    public void LoadingAShardIntoAColdHearthEndsTheHoldBeforeItsRepeatLightsIt()
    {
        var kiln = BuildKiln();
        HoldAsLocalPlayer(3);
        Assert.True(_world.World.RightClick.TryUseOrBeginCharge(World.InteractionReach, out _));
        Assert.Equal((1, false), (kiln.Fuel, kiln.Lit));
        Assert.True(_world.World.RightClick.IsHoldSpent);
    }

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 0)]
    // A connected client lights nothing itself but predicts the shard its server will spend
    [InlineData(false, true, 1)]
    public void ALitTargetSpendsAShardExceptInCreative(bool creative, bool client, int spent)
    {
        var world = new StubItemUseWorld
        {
            RaycastHits = true, RaycastHit = new Vector3(4, 5, 6), RaycastNormal = Vector3.UnitY,
            CanIgniteKilnResult = true, IsCreative = creative, DefersChance = client,
            // No tool instance backs a stack, so nothing can ever be cooling down
            ToolReadyResult = false,
        };
        world.Cells[(4, 5, 6)] = (ContentRegistry.RequireBlock("mud_brick_kiln").Id, 0);
        var context = new ItemUseContext(world, 5f, 0);

        Assert.True(Shard.HasUseTarget(context));
        Assert.True(Shard.OnUse(context, null).Applied);
        Assert.Equal(spent, world.Consumed);
        Assert.Equal(0, world.DamageCalls);
        Assert.Equal(client ? 0 : 1, world.IgnitedKilns.Count);
    }
}
