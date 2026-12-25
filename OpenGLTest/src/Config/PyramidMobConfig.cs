namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the desert pyramid's undead (<c>Entities/PyramidMobs</c>): the mummies, inside a pyramid and out on the
/// desert's sand at night, and the pharaoh, the burial chamber's miniboss. Numbers follow the difficulty ladder for
/// zone 4 against a full bronze kit with good trinkets (110 health, about 13 armor, a bronze sword's 14-15 a blow): a
/// mummy lands about 8-10 blows before that player falls and takes about 5-6 of theirs; the pharaoh takes about 60-120
/// seconds of steady hitting and is scaled up for every extra player in its chamber. Health pools are the entity files'
/// <c>hp</c>.
/// </summary>
public static class PyramidMobConfig
{
    // --- Mummy ---
    /// <summary>The mummy's body (its model stands about 1.85 blocks).</summary>
    public const float MummyHeight = 1.9f;
    public const float MummyHalfExtent = 0.4f;
    /// <summary>A slow shamble, well under a walking player's pace; the walk clip is authored at
    /// <see cref="MummyWalkClipSpeed"/>.</summary>
    public const float MummyWalkSpeed = 1.15f;
    public const float MummyWalkClipSpeed = 0.7f;
    public const float MummyJumpSpeed = 7.5f;
    public const float MummyShoveSpeed = 0.8f;
    /// <summary>The swing: reach, how near it walks before it stops, its hit (raw) and its cooldown.</summary>
    public const float MummyMeleeReach = 2.1f;
    public const float MummyStandoffBlocks = 1.3f;
    public const int MummyMeleeDamage = 25;
    public const float MummyMeleeCooldownSeconds = 1.7f;
    public const float MummyKnockbackSpeed = 6f;
    public const float MummyKnockbackLift = 3f;
    /// <summary>The lunge: launched at a target this far off, at this speed on the clip's leap, landing this hit within
    /// its own reach, then not again for its cooldown.</summary>
    public const float MummyLungeMinBlocks = 3.5f;
    public const float MummyLungeMaxBlocks = 7f;
    public const float MummyLungeSpeed = 7.5f;
    public const float MummyLungeLift = 3.2f;
    public const float MummyLungeReach = 2.6f;
    public const int MummyLungeDamage = 30;
    public const float MummyLungeCooldownSeconds = 6.5f;
    /// <summary>How long the rise clip and the spawn clip hold a mummy before it hunts (their lengths).</summary>
    public const float MummyDeathSeconds = 1.5f;

    // --- Mummies on the desert's surface ---
    /// <summary>The chance a mummy's desert spawn turn places one, by night and by day. The turn's interval and tries are
    /// the scorpions' (<see cref="ScorpionConfig.SurfaceSpawnIntervalSeconds"/>); by night its chance is the scorpions'
    /// daytime one times <see cref="NightCrowdFactor"/>, so a desert night brings as many mummies as a desert day brings
    /// scorpions (<c>DesertSurfaceSpawnTests</c> runs both under the shared caps).</summary>
    public const float NightSpawnChance = ScorpionConfig.DaySpawnChance * NightCrowdFactor;
    public const float DaySpawnChance = 0.06f;
    /// <summary>What the night's crowd costs a spawn turn: the goblins, slimes and night scorpions out under the same caps
    /// slow the shared timers (<c>MobCaps.SpawnHaste</c>) and refuse spots a quiet day would give. Measured: about 1.2
    /// night turns place what one day turn does.</summary>
    public const float NightCrowdFactor = 1.2f;
    /// <summary>The ring round a player a mummy rises in. It starts nearer than the scorpions': a mummy shambles at a third
    /// of their pace, so one raised past its notice radius would rarely reach anyone.</summary>
    public const float SurfaceSpawnMinRadius = 18f;
    public const float SurfaceSpawnMaxRadius = 40f;
    /// <summary>How long a mummy that rose by day stays out before it too sinks (one from the night sinks at dawn).</summary>
    public const float DayRiserStaySeconds = 150f;
    /// <summary>A surface mummy out by day sinks back into the sand over this long, this deep, and is gone.</summary>
    public const float SinkSeconds = 2.2f;
    public const float SinkDepthBlocks = 2.2f;

    // --- Pharaoh ---
    /// <summary>The pharaoh's body (its model stands about 2.45 blocks with the crown).</summary>
    public const float PharaohHeight = 2.5f;
    public const float PharaohHalfExtent = 0.55f;
    public const float PharaohWalkSpeed = 2.1f;
    public const float PharaohWalkClipSpeed = 1.6f;
    public const float PharaohJumpSpeed = 8.5f;
    /// <summary>Extra health share per player past the first in the chamber when the pharaoh wakes.</summary>
    public const float PharaohHealthPerExtraPlayer = 0.6f;
    /// <summary>The most players the scaling counts.</summary>
    public const int PharaohMaxScaledPlayers = 6;
    /// <summary>How near (blocks) a player must come to the throne to wake the pharaoh, and the bar's range.</summary>
    public const float PharaohWakeBlocks = 13f;
    public const float PharaohBossBarRangeBlocks = 40f;
    /// <summary>The three cuts of the combo: reach, hits (raw; the last is the heavy one), cooldown after the combo,
    /// and how much slower than authored its wind-up plays before the rage (the tell).</summary>
    public const float PharaohComboReach = 2.9f;
    public const int PharaohCutDamage = 22;
    public const int PharaohFinalCutDamage = 30;
    public const float PharaohComboCooldownSeconds = 2.6f;
    public const float PharaohComboWindupFactor = 1.3f;
    public const float PharaohCutKnockbackSpeed = 6f;
    public const float PharaohCutKnockbackLift = 2.5f;
    /// <summary>The crook raised: how often, and what a summon with no sarcophagus left to wake does instead (the
    /// sandstorm: a hit and a slowing on every player in the chamber within its radius).</summary>
    public const float PharaohSummonCooldownSeconds = 18f;
    public const float PharaohFirstSummonSeconds = 8f;
    public const float SandstormRadius = 16f;
    public const int SandstormDamage = 9;
    public const float SandstormSlownessScale = 1.5f;
    /// <summary>The cursed bolt: thrown at a target at least this far off, at this speed, carrying this hit and the
    /// curse (<c>effects/pharaohs_curse.json</c>) at this scale, then not again for its cooldown.</summary>
    public const float PharaohCurseMinBlocks = 4.5f;
    public const float PharaohCurseSpeed = 15f;
    public const int PharaohCurseDamage = 16;
    public const float PharaohCurseScale = 1f;
    public const float PharaohCurseCooldownSeconds = 5.5f;
    public const float PharaohCurseKnockbackSpeed = 3f;
    /// <summary>A single blow of at least this much (a charged heavy swing) staggers the pharaoh, at most once per
    /// cooldown.</summary>
    public const int PharaohStaggerHit = 28;
    public const float PharaohStaggerCooldownSeconds = 7f;
    /// <summary>Past half health the mask cracks: it moves faster, its cooldowns shorten and its blows hit harder.</summary>
    public const float PharaohRageSpeedFactor = 1.3f;
    public const float PharaohRageCooldownFactor = 0.7f;
    public const float PharaohRageDamageFactor = 1.2f;
    /// <summary>Seconds without a player near its pyramid before a woken pharaoh goes back to its throne (despawns and
    /// is raised fresh on the next visit).</summary>
    public const float PharaohAbandonSeconds = 30f;
    /// <summary>The death clip's length: the body stays while it plays.</summary>
    public const float PharaohDeathSeconds = 2.4f;

}
