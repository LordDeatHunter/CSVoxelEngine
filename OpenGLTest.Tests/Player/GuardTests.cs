using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Guard;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The guard: it comes up only after its raise time, turns a melee blow from the front (a heavy one only with a shield,
/// a projectile or area blow never), is spent by a block until it is lowered and raised again, costs its item's stamina
/// (a blow the pool cannot pay lands), and is spent by swapping its item away. The camera and a server player block
/// through it, a shield is worn by its blocks, and every shield guards for less than every sword.
/// </summary>
public sealed class GuardTests
{
    public GuardTests() => TestContent.EnsureLoaded();

    private static readonly GuardProfile Sword = new(25f, 0.15f, BlocksHeavy: false, "hit_rock");
    private static readonly GuardProfile Shield = new(8f, 0.12f, BlocksHeavy: true, "hit_wood");

    // Facing -Z (yaw -90): a blow from a mob in front (at -Z) pushes the player away from it, toward +Z
    private const float FacingNegZ = -90f;
    private static readonly Vector3 FromFront = new(0f, 0f, 1f);
    private static readonly Vector3 FromBehind = new(0f, 0f, -1f);
    private static readonly Vector3 FromSide = new(1f, 0f, 0f);

    private static PlayerGuard Up(GuardProfile profile)
    {
        var guard = new PlayerGuard();
        Assert.True(guard.Raise(profile, offhand: false, stamina: null, free: true));
        guard.Update(profile.RaiseSeconds + 0.01f, profile);
        Assert.Equal(GuardState.Up, guard.State);
        return guard;
    }

    [Fact]
    public void ARaiseTurnsNothingUntilItsRaiseTimeHasPassed()
    {
        var guard = new PlayerGuard();
        Assert.True(guard.Raise(Sword, offhand: false, stamina: null, free: true));
        guard.Update(Sword.RaiseSeconds * 0.5f, Sword);
        Assert.True(guard.IsRaised);
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
        guard.Update(Sword.RaiseSeconds, Sword);
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
    }

    [Fact]
    public void AGuardTurnsAFrontalMeleeBlowButNotOneFromTheFlankOrBehind()
    {
        Assert.False(Up(Sword).TryBlock(HitKind.Melee, FromBehind, FacingNegZ, null, true));
        Assert.False(Up(Sword).TryBlock(HitKind.Melee, FromSide, FacingNegZ, null, true));
        Assert.True(Up(Sword).TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
    }

    [Fact]
    public void OnlyAShieldTurnsAHeavyBlowAndNothingTurnsAProjectileOrAnAreaHit()
    {
        Assert.False(Up(Sword).TryBlock(HitKind.Heavy, FromFront, FacingNegZ, null, true));
        Assert.True(Up(Shield).TryBlock(HitKind.Heavy, FromFront, FacingNegZ, null, true));
        foreach (var profile in new[] { Sword, Shield })
        {
            Assert.False(Up(profile).TryBlock(HitKind.Projectile, FromFront, FacingNegZ, null, true));
            Assert.False(Up(profile).TryBlock(HitKind.Area, FromFront, FacingNegZ, null, true));
        }
    }

    [Fact]
    public void ABlockSpendsTheGuardUntilItIsLoweredAndRaisedAgain()
    {
        var guard = Up(Shield);
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
        Assert.Equal(GuardState.Spent, guard.State);
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
        // Holding on does not bring it back, nor does a second press without a release
        guard.Update(1f, Shield);
        Assert.False(guard.Raise(Shield, offhand: true, stamina: null, free: true));
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));

        guard.Lower();
        Assert.True(guard.Raise(Shield, offhand: true, stamina: null, free: true));
        guard.Update(Shield.RaiseSeconds + 0.01f, Shield);
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
    }

    [Fact]
    public void ABlockCostsItsItemsStaminaAndABlowThePoolCannotPayLands()
    {
        var stamina = new PlayerStamina();
        var guard = new PlayerGuard();
        Assert.True(guard.Raise(Sword, offhand: false, stamina, free: false));
        Assert.True(stamina.Current < stamina.Max);
        guard.Update(1f, Sword);
        var beforeBlock = stamina.Current;
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        Assert.Equal(beforeBlock - Sword.StaminaPerBlock, stamina.Current, 3);

        // Too tired to pay: the guard breaks and the blow lands
        while (stamina.Current >= Sword.StaminaPerBlock)
            Assert.True(stamina.TrySpend(1f, free: false));
        guard.Lower();
        Assert.True(guard.Raise(Sword, offhand: false, stamina, free: false) || stamina.Current < CombatConfig.GuardRaiseCost);
        guard.Update(1f, Sword);
        var left = stamina.Current;
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        Assert.Equal(left, stamina.Current);
        Assert.False(guard.RaisedAndAffordable(stamina, free: false));
    }

    [Fact]
    public void ARaiseThePoolCannotPayNeverComesUp()
    {
        var stamina = new PlayerStamina();
        while (stamina.Current >= CombatConfig.GuardRaiseCost)
            Assert.True(stamina.TrySpend(1f, free: false));
        var guard = new PlayerGuard();
        Assert.False(guard.Raise(Shield, offhand: true, stamina, free: false));
        guard.Update(1f, Shield);
        Assert.False(guard.IsRaised);
    }

    [Fact]
    public void SwappingTheGuardingItemAwaySpendsTheGuard()
    {
        var guard = Up(Shield);
        guard.Update(0.01f, Sword);
        Assert.Equal(GuardState.Spent, guard.State);
        guard.Update(0.01f, null);
        Assert.False(guard.IsRaised);
    }

    [Fact]
    public void TheCameraBlocksAFrontalBlowThroughItsGuardWithAWeakerShove()
    {
        var camera = new Camera(null, null) { Guard = Up(Shield) };
        camera.TestTeleport(new Vector3(0.5f, 1.62f, 0.5f), yaw: FacingNegZ, pitch: 0f);
        Assert.False(camera.TakeHit(10, HitKind.Melee, FromFront, 6f, 0f, "a goblin"));
        Assert.Null(camera.LastMobAttacker);
        // Spent: the next blow lands
        Assert.True(camera.TakeHit(10, HitKind.Melee, FromFront, 6f, 0f, "a goblin"));
    }

    [Fact]
    public void AServerPlayerBlocksWhatItsClientReportsGuardedAndWearsItsShield()
    {
        var player = new ServerPlayer(1, "A", Vector3.Zero) { Yaw = FacingNegZ };
        var shield = ContentRegistry.RequireItem("wooden_shield").Id;
        Assert.True(player.Inventory.Add(shield, 1, autoEquip: false));
        var instance = player.Inventory.ToolEntries().Single(t => t.ItemId == shield).InstanceId;
        Assert.True(player.Inventory.EquipTool(Inventory.OffhandIndex, instance));
        var durability = player.Inventory.ToolDurabilityLeft(instance);

        // Not reported: the blow lands
        var health = player.Status.Health;
        Assert.True(player.TakeHit(10, HitKind.Melee, FromFront, 4f, 0f));
        Assert.True(player.Status.Health < health);

        player.Flags = (byte)NetPlayerFlags.Guarding;
        player.UpdateGuard(1f);
        health = player.Status.Health;
        Assert.False(player.TakeHit(10, HitKind.Melee, FromFront, 4f, 0f));
        Assert.Equal(health, player.Status.Health);
        Assert.Equal(1, player.TakePendingGuardBlocks());
        Assert.True(player.Inventory.ToolDurabilityLeft(instance) < durability);

        // The client drops the report once it mirrors the block; a fresh report raises it again
        player.Flags = 0;
        player.UpdateGuard(0.01f);
        Assert.False(player.Status.Guard.IsRaised);
    }

    [Fact]
    public void EveryShieldGuardsForLessStaminaThanEverySword()
    {
        var guards = ItemRegistry.All.Where(i => i.Guard != null).ToList();
        var shields = guards.Where(i => i.Guard!.BlocksHeavy).ToList();
        var swords = guards.Where(i => i.Attack == AttackPattern.Sword).ToList();
        Assert.NotEmpty(shields);
        Assert.NotEmpty(swords);
        Assert.True(shields.Max(i => i.Guard!.StaminaPerBlock) < swords.Min(i => i.Guard!.StaminaPerBlock));
    }

    [Fact]
    public void AGuardBlockCostAndRaiseTimeOutsideTheirRangesRefuseTheItem()
    {
        Assert.Null(ItemLoader.ParseGuard(null, "test"));
        Assert.Throws<InvalidOperationException>(() =>
            ItemLoader.ParseGuard(new ItemDefinition.GuardDefinition(), "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseGuard(
            new ItemDefinition.GuardDefinition { StaminaPerBlock = 0f }, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseGuard(
            new ItemDefinition.GuardDefinition { StaminaPerBlock = 5f, RaiseSeconds = 3f }, "test"));
        Assert.NotNull(ItemLoader.ParseGuard(
            new ItemDefinition.GuardDefinition { StaminaPerBlock = 5f }, "test"));
    }
}
