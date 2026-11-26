using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Guard;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The guard: it comes up only after its raise time, turns a melee blow from the front (a heavy one or a projectile only
/// with a shield, an area blow never), goes on blocking while it is held and the pool pays its item's stamina (the last
/// of a short pool still turns one blow and breaks it until it is lowered and raised again; an empty pool blocks
/// nothing), judges a missile by the way it flew, and is spent by swapping its item away.
/// The camera and a server player block through it, a shield is worn by its blocks, every shield guards for less than
/// every sword, and a raised guard turns its item about the palm and cuts short a swing in flight.
/// </summary>
public sealed class GuardTests
{
    public GuardTests() => TestContent.EnsureLoaded();

    private static readonly GuardProfile Sword = new(25f, 0.15f, BlocksHeavy: false, "hit_rock", BlocksProjectiles: true);
    private static readonly GuardProfile Shield = new(8f, 0.12f, BlocksHeavy: true, "hit_wood", BlocksProjectiles: true);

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
    public void OnlyAShieldTurnsAHeavyBlowAndNothingTurnsAnAreaHit()
    {
        Assert.False(Up(Sword).TryBlock(HitKind.Heavy, FromFront, FacingNegZ, null, true));
        Assert.True(Up(Shield).TryBlock(HitKind.Heavy, FromFront, FacingNegZ, null, true));
        Assert.False(Up(Shield).TryBlock(HitKind.Heavy, FromBehind, FacingNegZ, null, true));
        Assert.True(Up(Sword).TryBlock(HitKind.Projectile, FromFront, FacingNegZ, null, true));
        foreach (var profile in new[] { Sword, Shield })
            Assert.False(Up(profile).TryBlock(HitKind.Area, FromFront, FacingNegZ, null, true));
    }

    [Fact]
    public void EveryGuardingItemInTheContentStopsProjectiles()
    {
        var guards = ItemRegistry.All.Where(i => i.Guard != null).ToList();
        Assert.NotEmpty(guards);
        Assert.All(guards, i => Assert.True(i.Guard!.BlocksProjectiles));
    }

    [Fact]
    public void AHeldGuardBlocksBlowAfterBlowUntilThePoolRunsOutWhichBreaksIt()
    {
        var stamina = new PlayerStamina();
        var guard = new PlayerGuard();
        Assert.True(guard.Raise(Shield, offhand: true, stamina, free: false));
        guard.Update(Shield.RaiseSeconds + 0.01f, Shield);

        // Every blow the pool pays for is blocked without letting go of the button
        var blocked = 0;
        while (stamina.Current >= Shield.StaminaPerBlock)
        {
            Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
            Assert.Equal(GuardState.Up, guard.State);
            blocked++;
        }
        Assert.True(blocked > 1);
        Assert.Equal(blocked, guard.Blocks);

        // What is left no longer covers a block: it still turns one more blow, which empties the pool and breaks the
        // guard. Holding on does not bring it back, even with the pool refilled, nor does a second press without a release
        Assert.True(stamina.Current > 0f);
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        Assert.Equal(0f, stamina.Current);
        Assert.Equal(GuardState.Spent, guard.State);
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        guard.Update(1f, Shield);
        Assert.False(guard.Raise(Shield, offhand: true, stamina: null, free: true));
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));

        guard.Lower();
        Assert.True(guard.Raise(Shield, offhand: true, stamina: null, free: true));
        guard.Update(Shield.RaiseSeconds + 0.01f, Shield);
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
    }

    [Fact]
    public void ARaisedGuardTurnsItsOwnHandsItemAboutThePalm()
    {
        var turn = new Vector3(0f, 90f, 70f);
        var model = new PlayerModel();
        model.SetGuard(1f, offhand: false, turn);
        for (var i = 0; i < 120; i++) model.Update(1f / 60f, 0f);
        Assert.Equal(Vector3.Zero, model.GuardRotationOffset(offhand: true));
        Assert.True((model.GuardRotationOffset(offhand: false) - turn).Length() < 0.5f);

        // Lowered, the turn eases back out
        model.SetGuard(0f, offhand: false);
        for (var i = 0; i < 120; i++) model.Update(1f / 60f, 0f);
        Assert.True(model.GuardRotationOffset(offhand: false).Length() < 0.5f);

        // The turn is about the palm: the spot of the item the fist grips at rest is still in the fist
        var sword = ContentRegistry.RequireItem("iron_sword");
        var hand = Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(1f, 2f, 3f);
        var grip = new Vector3(0.03f, 0.1f, -0.04f);
        var rest = HeldItemPose.Pose(hand, sword.DisplayMatrix(), 0.5f, grip);
        var palm = Vector3.Transform(grip, hand);
        Assert.True(Matrix4x4.Invert(rest, out var toItem));
        var gripped = Vector3.Transform(palm, toItem);
        var turned = HeldItemPose.Turned(rest, HeldItemPose.Pose(hand, sword.DisplayMatrix(turn), 0.5f, grip), hand, grip, grip);
        Assert.True((Vector3.Transform(gripped, turned) - palm).Length() < 1e-4f);
        Assert.NotEqual(rest, turned);

        // A sword's grip sinks into the fist as its guard comes up; a shield's stays where it is strapped
        model.SetGuard(1f, offhand: false, turn);
        for (var i = 0; i < 120; i++) model.Update(1f / 60f, 0f);
        var raisedGrip = HeldItemPose.GuardGrip(model, offhand: false, grip);
        Assert.True((raisedGrip - HeldItemPose.SwordGuardGrip).Length() < 0.01f);
        Assert.Equal(grip, HeldItemPose.GuardGrip(model, offhand: true, grip));
        var sunk = HeldItemPose.Turned(rest, HeldItemPose.Pose(hand, sword.DisplayMatrix(turn), 0.5f, grip), hand, grip, raisedGrip);
        Assert.True((Vector3.Transform(gripped, sunk) - Vector3.Transform(raisedGrip, hand)).Length() < 1e-4f);
    }

    [Fact]
    public void CancelingABladeSwingFreesTheArmAtOnce()
    {
        var model = new PlayerModel();
        model.StartSword(SwordSwing.Cut);
        model.Update(0.05f, 0f);
        Assert.True(model.IsSwordSwinging);
        model.CancelBladeSwing();
        Assert.False(model.IsSwordSwinging);
        Assert.Equal(Vector3.Zero, model.HeldItemRotationOffset);

        model.StartSlice(1);
        model.Update(0.05f, 0f);
        Assert.True(model.IsSlicing);
        model.CancelBladeSwing();
        Assert.False(model.IsSlicing);

        model.StartSwordCharge();
        model.CancelBladeSwing();
        Assert.False(model.IsChargingSword);
        Assert.False(model.IsSwordSwinging);
    }

    [Fact]
    public void ABlockCostsItsItemsStaminaAndAnEmptyPoolBlocksNothing()
    {
        var stamina = new PlayerStamina();
        var guard = new PlayerGuard();
        Assert.True(guard.Raise(Sword, offhand: false, stamina, free: false));
        Assert.True(stamina.Current < stamina.Max);
        guard.Update(1f, Sword);
        var beforeBlock = stamina.Current;
        Assert.True(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        Assert.Equal(beforeBlock - Sword.StaminaPerBlock, stamina.Current, 3);

        // Nothing left to pay with: the guard breaks and the blow lands
        Assert.True(guard.RaisedAndAffordable(stamina, free: false));
        stamina.Drain(stamina.Max);
        Assert.False(guard.RaisedAndAffordable(stamina, free: false));
        Assert.False(guard.TryBlock(HitKind.Melee, FromFront, FacingNegZ, stamina, free: false));
        Assert.Equal(GuardState.Spent, guard.State);
    }

    [Fact]
    public void AMissileIsJudgedByTheWayItFlewNotByWhereItTouchedTheBody()
    {
        // An arrow flying +Z into a player facing -Z touches the body past its center, off to one side
        var eye = new Vector3(0.5f, 1.62f, 0.5f);
        var from = MobTargets.MissileSource(eye, eye + new Vector3(0.25f, -0.4f, 0.1f), new Vector3(0f, -3f, 20f));
        var away = new Vector3(eye.X - from.X, 0f, eye.Z - from.Z);
        Assert.True(GuardRules.FromFront(FacingNegZ, away));
        Assert.True(Up(Shield).TryBlock(HitKind.Projectile, away, FacingNegZ, null, true));

        // The same touch from an arrow flying the other way is a hit in the back
        from = MobTargets.MissileSource(eye, eye + new Vector3(0.25f, -0.4f, 0.1f), new Vector3(0f, -3f, -20f));
        Assert.False(GuardRules.FromFront(FacingNegZ, new Vector3(eye.X - from.X, 0f, eye.Z - from.Z)));

        // Dropping straight down, it comes from where it is
        var above = eye + new Vector3(0.2f, 1f, 0f);
        Assert.Equal(above, MobTargets.MissileSource(eye, above, new Vector3(0f, -9f, 0f)));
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
        // Still up for the next frontal blow, while one from behind lands
        Assert.False(camera.TakeHit(10, HitKind.Melee, FromFront, 6f, 0f, "a goblin"));
        Assert.True(camera.TakeHit(10, HitKind.Melee, FromBehind, 6f, 0f, "a goblin"));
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

        // The guard holds for the next blow while the report stands
        Assert.False(player.TakeHit(10, HitKind.Melee, FromFront, 4f, 0f));
        Assert.Equal(1, player.TakePendingGuardBlocks());

        // The client drops the report (the button came up, or its pool ran short): the guard lowers
        player.Flags = 0;
        player.UpdateGuard(0.01f);
        Assert.False(player.Status.Guard.IsRaised);
    }

    [Fact]
    public void ASwordGuardsForMoreStaminaThanTheShieldOfItsOwnMetalButNotMuchMore()
    {
        var checkedPairs = 0;
        foreach (var shield in ItemRegistry.All.Where(i => i.Guard?.BlocksHeavy == true))
        {
            var metal = shield.SourceName.Replace("_shield", "", StringComparison.Ordinal);
            if (!ContentRegistry.TryResolveItem(metal + "_sword", out var swordId)
                || ItemRegistry.TryGet(swordId) is not { Guard: { } sword }) continue;
            checkedPairs++;
            Assert.True(sword.StaminaPerBlock > shield.Guard!.StaminaPerBlock, metal);
            // A sword is a tier or two behind the shield, not an order of magnitude: arrows must stay blockable
            Assert.True(sword.StaminaPerBlock <= shield.Guard.StaminaPerBlock * 2.5f, metal);
        }
        Assert.True(checkedPairs >= 3);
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
