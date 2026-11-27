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
        creative || inventory.CountFor(bow.AmmoId) > 0;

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

    /// <summary>The damage the arrow deals a mob it strikes.</summary>
    internal static float Damage(BowProfile bow, float charge01) => MathF.Max(1f, bow.Damage * Power(charge01));
}
