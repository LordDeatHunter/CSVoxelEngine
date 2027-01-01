using System;

namespace VoxelEngine.Items;

/// <summary>
/// The abilities a piece of gear may grant its wearer (an item's <c>equip.abilities</c>), as flags so the worn set's
/// union is one value, read through the cached <c>Equipment.Has</c>. The consumers: <see cref="AirJump"/> in
/// <c>Camera.GearAirJump</c> and <c>ServerPlayer.AirJumps</c>; <see cref="NoFallDamage"/> in
/// <c>PlayerHealth.NegatesFallDamage</c> (inside its <c>TakeDamage</c>) and <c>ServerPlayer.ObserveAcceptedState</c>;
/// <see cref="ExtraAir"/> in <c>Breath.SetMaxAir</c> from <c>PlayerHealth.ApplyGear</c> (<c>GearConfig.ExtraAirFactor</c>);
/// <see cref="Magnet"/> in <c>DropCollector.Range</c> from <c>DropPickup</c> (<c>GearConfig.MagnetRangeFactor</c>);
/// <see cref="BoneShrapnel"/> in <c>ShrapnelProfile.Resolve</c>, read by <c>LeftClickAction</c>'s strike sites;
/// <see cref="ClearWaterSight"/> in <c>Camera.GearWaterSight</c>, read by <c>FrameLighting</c> through <c>WaterGoggles</c>;
/// <see cref="WispFriend"/> in <c>IMobTarget.IsWispFriend</c> (<c>Camera</c>, <c>ServerPlayer</c>), read by <c>FireWisp</c>;
/// <see cref="LedgeClimb"/> in <c>Camera.GearLedgeClimb</c>, read by <c>PlayerPhysics</c> (<c>Player/Ledge</c>), and in
/// <c>ServerPlayer.LedgeHeld</c>, read by the server's movement rules, fall tracker and intent replay;
/// <see cref="SpringJump"/> in <c>Camera.GearSpringJump</c>, read by <c>PlayerPhysics</c>, and in
/// <c>ServerPlayer.GearJumpFactor</c>, read by the server's movement rules;
/// <see cref="NightVision"/> in <c>Camera.GearNightVision</c>, read by <c>FrameLighting</c> through
/// <c>Effects.Lighting.NightVision</c>.
/// </summary>
[Flags]
public enum GearAbility : ushort
{
    /// <summary>No ability.</summary>
    None = 0,

    /// <summary>One free jump in the air, reset on landing.</summary>
    AirJump = 1,

    /// <summary>No fall damage.</summary>
    NoFallDamage = 2,

    /// <summary>A longer breath under water.</summary>
    ExtraAir = 4,

    /// <summary>A wider pickup radius for item drops.</summary>
    Magnet = 8,

    /// <summary>A landed hit also sprays bone fragments (<see cref="ShrapnelProfile"/>).</summary>
    BoneShrapnel = 16,

    /// <summary>A far clearer view under water: the wet fog reaches further and the deep darkens less.</summary>
    ClearWaterSight = 32,

    /// <summary>Fire wisps take the wearer for one of their own and leave it be, unless it hurts one.</summary>
    WispFriend = 64,

    /// <summary>A ledge at head height can be caught, hung from and climbed over (<c>Player/Ledge</c>).</summary>
    LedgeClimb = 128,

    /// <summary>Every jump rises <c>GearConfig.SpringJumpExtraBlocks</c> higher and costs no stamina.</summary>
    SpringJump = 256,

    /// <summary>The dark is lit for the wearer's own eyes alone.</summary>
    NightVision = 512,
}
