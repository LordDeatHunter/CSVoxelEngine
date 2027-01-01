using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player.Guard;

/// <summary>
/// The guard's rules, GL-free and shared by singleplayer, a client and the server: what in hand guards, which blows a
/// guard can turn, and whether a blow comes from the front it covers.
/// </summary>
public static class GuardRules
{
    /// <summary>
    /// What guards for a player holding <paramref name="inventory"/>: a guarding item in a usable offhand (a shield)
    /// first, else a guarding item in the main hand (a sword), else nothing. <paramref name="offhand"/> says which hand.
    /// </summary>
    public static GuardProfile? SourceOf(Inventory inventory, out bool offhand)
    {
        if (inventory.OffhandUsable && inventory.OffhandItem?.Guard is { } shield)
        {
            offhand = true;
            return shield;
        }
        offhand = false;
        return inventory.MainHandItem?.Guard;
    }

    /// <summary>Whether a guard of <paramref name="profile"/> can turn a <paramref name="kind"/> blow at all: any guard
    /// turns a melee blow, only a sturdy one (a shield) a heavy one, only a broad one (a shield again) a projectile, and
    /// nothing turns an area hit.</summary>
    public static bool Turns(GuardProfile profile, HitKind kind) => kind switch
    {
        HitKind.Melee => true,
        HitKind.Heavy => profile.BlocksHeavy,
        HitKind.Projectile => profile.BlocksProjectiles,
        _ => false,
    };

    /// <summary>
    /// Whether a blow that pushes the player along <paramref name="awayHorizontal"/> (from the attacker toward the player)
    /// comes from inside the cone in front of a player facing <paramref name="yawDegrees"/>, half
    /// <see cref="CombatConfig.GuardHalfAngleDegrees"/> wide. A blow with no direction (straight down, from inside the
    /// body) is never in front.
    /// </summary>
    public static bool FromFront(float yawDegrees, Vector3 awayHorizontal)
    {
        var toAttacker = new Vector3(-awayHorizontal.X, 0f, -awayHorizontal.Z);
        if (toAttacker.LengthSquared() < 1e-6f) return false;
        var yaw = MathUtils.ToRadians(yawDegrees);
        var facing = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw));
        return Vector3.Dot(facing, Vector3.Normalize(toAttacker))
               >= MathF.Cos(MathUtils.ToRadians(CombatConfig.GuardHalfAngleDegrees));
    }
}
