using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The blades' left click as the attack loop runs it, seen through the attacks a client sends as its swings land: a click
/// let go in time goes on with the combo, a press held charges the sword's heavy blow and never adds a combo swing, and a
/// blade without a heavy blow never chains while the button is held.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BladeAttackTests : IDisposable
{
    private const float Dt = 1f / 60f;
    // An ordinary quick click, well inside the tap window
    private const float ClickSeconds = CombatConfig.HeavyTapSeconds * 0.5f;

    private readonly World _world;
    private readonly List<NetAttackKind> _landed = [];

    public BladeAttackTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        _world.Camera.TestTeleport(new Vector3(0.5f, 300f, 0.5f), yaw: -90f, pitch: 0f);
        _world.IntentRaised += intent =>
        {
            if (intent.Kind == NetIntentKind.Attack) _landed.Add(intent.Attack);
        };
    }

    public void Dispose() => _world.SaveAndDispose();

    private void Hold(string item)
    {
        Assert.True(_world.Inventory.Add(ContentRegistry.RequireItem(item).Id));
        _world.Inventory.Select(0);
    }

    private void Run(float seconds, bool holding)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            _world.Player.Update(Dt, 0f);
            _world.LeftClick.UpdateBlockBreaking(Dt, holding);
        }
    }

    private void Click()
    {
        Run(ClickSeconds, holding: true);
        Run(Dt, holding: false);
    }

    private static float ChargeSeconds(string sword) =>
        CombatConfig.HeavyTapSeconds + ContentRegistry.RequireItem(sword).Heavy!.ChargeSeconds;

    [Fact]
    public void ClicksLetGoWhileASwingPlaysRunTheChain()
    {
        Hold("iron_sword");
        Click();
        Run(0.2f, holding: false);
        Click();
        Run(PlayerModel.SwordDuration(SwordSwing.Cut), holding: false);
        Click();
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.SwordCut, NetAttackKind.SwordBackCut, NetAttackKind.SwordChop], _landed);
    }

    [Fact]
    public void AClickLetGoJustAfterASwingStillContinuesTheChain()
    {
        Hold("iron_sword");
        Click();
        // Pressed before the cut is over, let go after it
        Run(PlayerModel.SwordDuration(SwordSwing.Cut) - ClickSeconds * 0.5f, holding: false);
        Click();
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.SwordCut, NetAttackKind.SwordBackCut], _landed);
    }

    [Fact]
    public void APressHeldThroughASwingChargesTheHeavyBlowInsteadOfTheCombo()
    {
        Hold("iron_sword");
        Click();
        Run(0.2f, holding: false);
        Run(PlayerModel.SwordDuration(SwordSwing.Cut) + ChargeSeconds("iron_sword") + 0.2f, holding: true);
        Assert.True(_world.Player.IsChargingSword);
        Assert.Equal([NetAttackKind.SwordCut], _landed);
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.SwordCut, NetAttackKind.SwordHeavy], _landed);
    }

    [Fact]
    public void AHoldLetGoWhileTheSwingStillPlaysAddsNothing()
    {
        Hold("iron_sword");
        Click();
        Run(CombatConfig.HeavyTapSeconds * 2f, holding: true);
        Assert.False(_world.Player.IsChargingSword);
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.SwordCut], _landed);
    }

    [Fact]
    public void AChargeLetGoTooEarlyStartsTheChainOverRatherThanGoingOnWithIt()
    {
        Hold("iron_sword");
        Click();
        Run(PlayerModel.SwordDuration(SwordSwing.Cut) + 0.05f, holding: false);
        // Pressed inside the chain's window, but held into a charge
        Run(CombatConfig.HeavyTapSeconds + 0.05f, holding: true);
        Assert.True(_world.Player.IsChargingSword);
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.SwordCut, NetAttackKind.SwordCut], _landed);
    }

    [Fact]
    public void ADaggerSwingsAtOnceAndNeverChainsWhileHeld()
    {
        Hold("obsidian_dagger");
        Run(Dt, holding: true);
        Assert.True(_world.Player.IsSlicing);
        Run(4f, holding: true);
        Run(1f, holding: false);
        Assert.Equal([NetAttackKind.Slice], _landed);
    }

    [Fact]
    public void ADaggersClickAddsTheReturnSwing()
    {
        Hold("obsidian_dagger");
        Click();
        Run(0.2f, holding: false);
        Click();
        Run(4f, holding: false);
        Assert.Equal([NetAttackKind.Slice, NetAttackKind.SliceReturn], _landed);
    }

    [Fact]
    public void AnotherBladeInHandDropsTheChargeAndTheBufferedSwing()
    {
        Hold("iron_sword");
        Run(ChargeSeconds("iron_sword") + 0.1f, holding: true);
        Assert.True(_world.Player.IsChargingSword);
        Assert.True(_world.Inventory.Add(ContentRegistry.RequireItem("obsidian_dagger").Id));
        _world.Inventory.Select(1);
        Run(1f, holding: true);
        Assert.False(_world.Player.IsChargingSword);
        Assert.False(_world.Camera.ChargingHeavy);
        Run(4f, holding: false);
        Assert.Empty(_landed);
    }
}
