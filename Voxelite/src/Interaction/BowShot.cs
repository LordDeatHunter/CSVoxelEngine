using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player.Posing;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The rules of a bow's shot, GL-free and shared by the local player, a server replaying a client's release and the
/// tests: whether a draw may start (<see cref="CanDraw"/>), whether a release fires (<see cref="Fires"/>), and the
/// arrow's speed, damage and criticality for the charge it was drawn to. The launch itself is
/// <see cref="ThrowAction.ShootFor"/>.
/// </summary>
internal static class BowShot
{
    /// <summary>Whether a draw of <paramref name="bow"/> may begin: a creative player always draws, anyone else needs
    /// at least one of its ammo in <paramref name="inventory"/>.</summary>
    internal static bool CanDraw(BowProfile bow, Inventory inventory, bool creative) =>
        creative || AmmoIn(bow, inventory) != 0;

    /// <summary>What <paramref name="bow"/> shoots out of <paramref name="inventory"/>: its own ammo when any is carried,
    /// else the first of <see cref="BowProfile.AlsoShoots"/> that is, else 0. A server picks the same from its copy of
    /// the player's inventory, so the shot its client predicted spends the same item.</summary>
    internal static ushort AmmoIn(BowProfile bow, Inventory inventory)
    {
        if (inventory.CountFor(bow.AmmoId) > 0) return bow.AmmoId;
        foreach (var id in bow.AlsoShoots)
            if (inventory.CountFor(id) > 0) return id;
        return 0;
    }

    /// <summary>How many shots <paramref name="bow"/> has in <paramref name="inventory"/>: the carried count of what
    /// <see cref="AmmoIn"/> would fire (every stack of it), 0 with none. The ammo counter on the bow's slot shows it.</summary>
    internal static int AmmoCount(BowProfile bow, Inventory inventory) => inventory.CountFor(AmmoIn(bow, inventory));

    /// <summary>Whether letting a draw go at <paramref name="charge01"/> shoots: a tap that drew nothing
    /// (<see cref="BowPose.MinReleaseCharge"/> or less) only drops the arms.</summary>
    internal static bool Fires(float charge01) => charge01 > BowPose.MinReleaseCharge;

    /// <summary>Whether a shot at <paramref name="charge01"/> is critical: only a full draw is.</summary>
    internal static bool Critical(float charge01) => charge01 >= 1f;

    /// <summary>The share of the bow's speed and damage a release at <paramref name="charge01"/> carries:
    /// <see cref="PlayerConfig.BowMinPower"/> at the least, all of it at a full draw, eased in.</summary>
    internal static float Power(float charge01)
    {
        var t = MathUtils.Clamp01(charge01);
        return MathUtils.Lerp(PlayerConfig.BowMinPower, 1f, t * t);
    }

    /// <summary>The arrow's launch velocity along <paramref name="direction"/> (any length; a zero one shoots +X).</summary>
    internal static Vector3 Velocity(BowProfile bow, Vector3 direction, float charge01)
    {
        if (direction.LengthSquared() < 1e-8f) direction = Vector3.UnitX;
        return Vector3.Normalize(direction) * (bow.Speed * Power(charge01));
    }

    /// <summary>The damage the shot <paramref name="ammoId"/> deals a mob it strikes: the bow's own plus what the
    /// ammo adds (a pebble's thrown damage, an arrow's <see cref="Item.ShotDamage"/>), scaled by the draw.</summary>
    internal static float Damage(BowProfile bow, float charge01, ushort ammoId) =>
        MathF.Max(1f, (bow.Damage + AmmoDamage(ItemRegistry.TryGet(ammoId))) * Power(charge01));

    private static float AmmoDamage(Item? ammo) => ammo == null ? 0f : (ammo.ThrowDamage ?? 0f) + ammo.ShotDamage;

    /// <summary>What one arrow of a full draw deals (<see cref="Damage"/>), with the weakest and with the strongest of the
    /// things <paramref name="bow"/> shoots; the same twice for a bow that shoots one thing.</summary>
    internal static (float Least, float Most) FullDrawDamage(BowProfile bow)
    {
        var least = Damage(bow, 1f, bow.AmmoId);
        var most = least;
        foreach (var id in bow.AlsoShoots)
        {
            var damage = Damage(bow, 1f, id);
            least = MathF.Min(least, damage);
            most = MathF.Max(most, damage);
        }
        return (least, most);
    }
}
