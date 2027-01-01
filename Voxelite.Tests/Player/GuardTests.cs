using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player.Guard;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class GuardTests
{
    public GuardTests() => TestContent.EnsureLoaded();

    private static readonly GuardProfile Sword = new(25f, 0.15f, BlocksHeavy: false, "hit_rock", BlocksProjectiles: true);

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
    public void AGuardTurnsAFrontalMeleeBlowButNotOneFromTheFlankOrBehind()
    {
        Assert.False(Up(Sword).TryBlock(HitKind.Melee, FromBehind, FacingNegZ, null, true));
        Assert.False(Up(Sword).TryBlock(HitKind.Melee, FromSide, FacingNegZ, null, true));
        Assert.True(Up(Sword).TryBlock(HitKind.Melee, FromFront, FacingNegZ, null, true));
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
}
