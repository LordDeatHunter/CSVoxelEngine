namespace VoxelEngine.Config;

/// <summary>
/// Combat tuning. Stamina (<see cref="VoxelEngine.Player.PlayerStamina"/>): a generous pool that refills faster the
/// less the player does; sprinting drains it, and jumps, guard raises, blocks and heavy attacks spend from it. The guard
/// (<see cref="VoxelEngine.Player.Guard.PlayerGuard"/>): what raising it costs and what it turns; each guarding item's
/// own block cost and raise time are data (item JSON <c>guard</c>).
/// </summary>
public static class CombatConfig
{
    /// <summary>How close to a mob's body the crosshair may come down on the floor before it and still strike it, in
    /// blocks (<see cref="VoxelEngine.Interaction.SwingAim"/>): enough for a small one at the player's feet, too little
    /// to take the click from a block looked at for itself.</summary>
    public const float AimFloorMargin = 0.35f;

    /// <summary>How far above a mob's feet a surface still counts as the floor it stands on, in blocks (a layer of snow,
    /// a path's edge); anything higher is cover, and the click on it is the block's.</summary>
    public const float AimFloorStep = 0.2f;

    /// <summary>The size of the stamina pool.</summary>
    public const float StaminaMax = 100f;

    /// <summary>Refill per second standing still on the ground (or floating idle in water).</summary>
    public const float IdleRegenPerSecond = 35f;

    /// <summary>Refill per second walking, sneaking or swimming.</summary>
    public const float WalkRegenPerSecond = 20f;

    /// <summary>Refill per second in the air (a jump, a fall).</summary>
    public const float AirborneRegenPerSecond = 8f;

    /// <summary>Drain per second while sprinting: a full pool lasts about eleven seconds of sprint.</summary>
    public const float SprintDrainPerSecond = 9f;

    /// <summary>Seconds after a spend (or the end of a sprint) before the pool starts refilling.</summary>
    public const float RegenPauseSeconds = 0.5f;

    /// <summary>What a jump costs (a ground jump, a swim hop or an air jump). Refused when the pool is short.</summary>
    public const float JumpCost = 5f;

    /// <summary>What a boost swim stroke costs (sprint held in water). Refused, leaving a plain paddle stroke, when the
    /// pool is short or exhausted; boost-swimming refills nothing in between (<see cref="VoxelEngine.Player.StaminaActivity.SwimBoosting"/>).</summary>
    public const float SwimBoostCost = 8f;

    /// <summary>Seconds a dodge lasts (<see cref="VoxelEngine.Player.Dodge.PlayerDodge"/>): the slide, the burst
    /// that carries the body and the time no blow lands.</summary>
    public const float DodgeSeconds = 0.55f;

    /// <summary>Seconds after a dodge ends before the next may start, so dodges cannot be chained into one long
    /// invulnerability.</summary>
    public const float DodgeCooldownSeconds = 0.35f;

    /// <summary>What a dodge costs. Refused (the press is an ordinary jump) when the pool is short.</summary>
    public const float DodgeCost = 15f;

    /// <summary>The horizontal speed a dodge starts at, in blocks/s: the sprint's, so the server's movement rules
    /// allow it.</summary>
    public const float DodgeStartSpeed = 12f;

    /// <summary>The horizontal speed a dodge has eased off to by its end, in blocks/s.</summary>
    public const float DodgeEndSpeed = 4f;

    /// <summary>The share of the pool an emptied (exhausted) player must refill before sprinting again.</summary>
    public const float ExhaustedRecoverShare = 0.25f;

    /// <summary>What raising a guard costs: a raise the pool cannot pay never comes up.</summary>
    public const float GuardRaiseCost = 3f;

    /// <summary>Half the angle of the cone in front of the player a raised guard covers, in degrees: a blow from
    /// outside it (a flank, behind) lands.</summary>
    public const float GuardHalfAngleDegrees = 60f;

    /// <summary>The share of a blocked blow's knockback (and lift) the player still takes.</summary>
    public const float GuardBlockedKnockbackShare = 0.3f;

    /// <summary>The walk speed factor while a guard is raised (no sprint at all).</summary>
    public const float GuardMoveFactor = 0.6f;

    /// <summary>The durability a block wears off the guarding item (a shield), when it has any.</summary>
    public const int GuardWearPerBlock = 1;

    /// <summary>The raise time of a guard whose item JSON names none, in seconds.</summary>
    public const float DefaultGuardRaiseSeconds = 0.12f;

    /// <summary>The sound group a block plays when its item JSON names none (a metal ring).</summary>
    public const string DefaultGuardSound = "hit_rock";

    /// <summary>Seconds a press on a blade may be held and still count as a click, which starts or continues its combo;
    /// held longer it never does, and a blade with a heavy attack rises and starts charging. Longer than an unhurried
    /// click, and shorter than the window after a swing (<see cref="Interaction.SwordCombo.ChainWindowSeconds"/>), so a
    /// click made as a swing ends still counts.</summary>
    public const float HeavyTapSeconds = 0.2f;

    /// <summary>What a heavy blow let go the moment the blade went up deals, as a multiple of the blade's
    /// <c>entityDamage</c>: an ordinary cut's worth, so with its slow swing it never beats simply clicking. The charge
    /// raises it evenly from here to the blade's own <see cref="Items.HeavyProfile.DamageFactor"/>.</summary>
    public const float HeavyUnchargedDamageFactor = 1f;

    /// <summary>The walk speed factor while a heavy blow is charging (no sprint).</summary>
    public const float HeavyChargeMoveFactor = 0.5f;

    /// <summary>How hard a block jolts the view (<see cref="VoxelEngine.Player.Camera.AddShake"/>).</summary>
    public const float GuardBlockShake = 0.3f;

    /// <summary>The jolt of the view when a guard breaks (the pool ran out under it).</summary>
    public const float GuardBreakShake = 0.7f;
}
