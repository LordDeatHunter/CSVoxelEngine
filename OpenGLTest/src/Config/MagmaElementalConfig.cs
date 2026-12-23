namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Magma Elemental, the volcano dungeon's boss (<c>MagmaElemental</c>, its fight <c>MagmaFight</c>, its
/// pattern book <c>MagmaPhrases</c> and its arena <c>MagmaArena</c>). The fight is a loop: it surfaces at a station,
/// plays a phrase of announced attacks, is spent for a moment (the opening), dives and travels under the lava to the
/// next station. Every damaging attack is marked on the ground for at least <see cref="MinAnnounceSeconds"/>.
/// </summary>
public static class MagmaElementalConfig
{
    // --- The body ---
    // Up it stands on a stem of magma StandRise over the lava it rose from (the arena's deck hangs that high, so its
    // arms work at the deck's level), Height tall from the lava to its crest; down it is under the lava, a body
    // SubmergedHeight tall at the surface that takes no damage. Its bar shows within BossBarRangeBlocks.
    public const float StandRise = WorldGenerationConfig.VolcanoArenaDeckRise;
    public const float Height = 6f + StandRise;
    public const float SubmergedHeight = 0.8f;
    public const float HalfExtent = 1.6f;
    public const float BossBarRangeBlocks = 64f;
    // How fast it turns to square up to a target between attacks (degrees a second, a damped turn's rate)
    public const float TurnRate = 9f;
    // An attack starts once it faces its target within this (radians), or after FaceTimeoutSeconds
    public const float FaceToleranceRadians = 0.12f;
    public const float FaceTimeoutSeconds = 0.6f;

    // --- Stations and travel ---
    // It surfaces in the well or in one of the lake's bays (MagmaArena.Stations). Down, it glides
    // TravelSpeed toward the next station, whose surfacing ring (SurfaceMarkRadius) fills as it nears; it is down at
    // least MinSubmergedSeconds, so the ring is always read first.
    public const float TravelSpeed = 9f;
    public const float MinSubmergedSeconds = 1.1f;
    public const float SurfaceMarkRadius = 2.6f;

    // --- Phases ---
    // Phase 2 starts at Phase2Share of its health and phase 3 at Phase3Share; a blow never takes it past the next
    // threshold before the transition (the untouchable enrage clip) has played. While its crust is whole it takes
    // CrustDamageShare of a blow; spent, the whole blow.
    public const float Phase2Share = 0.66f;
    public const float Phase3Share = 0.33f;
    public const float CrustDamageShare = 0.6f;

    // --- The beat ---
    // No mark strikes sooner than MinAnnounceSeconds after it is laid. A phase's wind-ups play WindupFactor times as long
    // as authored (phase 1 teaches), it rests RecoverSeconds between two attacks of a phrase and is spent SpentSeconds
    // after the phrase's heavy attack. Indexed by phase - 1.
    public const float MinAnnounceSeconds = 0.8f;
    public static readonly float[] WindupFactor = [1.3f, 1.1f, 1f];
    public static readonly float[] RecoverSeconds = [0.55f, 0.35f, 0.2f];
    public static readonly float[] SpentSeconds = [3.6f, 3.1f, 2.6f];

    // --- The fight's bounds ---
    // A target is in the fight inside ArenaRadius of the axis, between ArenaBelow under the lava and ArenaAbove over it (the
    // chamber's roof: the shaft over it is outside).
    // With nobody in the fight for ResetSeconds it heals, returns to phase 1 and sleeps in the well; it wakes (the
    // entrance) when a target comes within WakeRadius.
    public const float ArenaRadius = WorldGenerationConfig.VolcanoChamberRadius;
    public const float ArenaBelow = 3f;
    public const float ArenaAbove = WorldGenerationConfig.VolcanoChamberCenterY + WorldGenerationConfig.VolcanoChamberHalfHeight
                                    - (WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1);
    public const float ResetSeconds = 8f;
    public const float WakeRadius = WorldGenerationConfig.VolcanoArenaRadius + 2f;

    // --- Reach ---
    // A target within MeleeReach of the body, its feet between StrikeBelow under and StrikeAbove over the lava, is in
    // reach of the arms; with nobody there a close attack becomes its ranged stand-in.
    public const float MeleeReach = 7.5f;
    public const float StrikeBelow = 1f;
    public const float StrikeAbove = 7f;

    // --- Slam, crush, smash: fists on a marked disc ---
    // A one-armed slam lands SlamAhead in front and SlamSide to its arm's side, SlamRadius round; the two-fisted crush
    // (the combo's delayed last beat, from phase 2) and smash (the heavy) land CrushAhead in front.
    public const float SlamAhead = 4.2f;
    public const float SlamSide = 1.3f;
    public const float SlamRadius = 2.7f;
    public const float CrushAhead = 4.4f;
    public const float CrushRadius = 3.3f;
    public const float SmashRadius = 3.8f;
    public const int SlamDamage = 20;
    public const int CrushDamage = 26;
    public const int SmashDamage = 30;
    public const float StrikeKnockbackSpeed = 7f;
    public const float StrikeKnockbackLift = 4.5f;
    public const float StrikeBurnScale = 0.8f;

    // --- Sweep: one arm low across a cone ---
    // From SweepInner to SweepOuter of the body, SweepHalfAngleDegrees either side of a line turned
    // SweepTurnDegrees toward its arm; only grounded targets (a jump clears it).
    public const float SweepInner = 1.6f;
    public const float SweepOuter = 7.5f;
    public const float SweepHalfAngleDegrees = 70f;
    public const float SweepTurnDegrees = 35f;
    public const int SweepDamage = 16;
    public const float SweepKnockbackSpeed = 5f;
    public const float SweepKnockbackLift = 3f;

    // --- Boulders (the smash) ---
    // A smash shakes one boulder onto every target in the fight and BoulderExtras[phase - 1] more onto footing within
    // BoulderScatterBlocks of a target, each on a marked shadow BoulderRadius round. The first lands
    // BoulderFirstSeconds after the smash and each next BoulderGapSeconds later; a boulder flies BoulderFlightSeconds
    // from the chamber's wall, BoulderLaunchHeight over the lava and BoulderWallInset in from it.
    public static readonly int[] BoulderExtras = [2, 4, 6];
    public const float BoulderScatterBlocks = 7f;
    public const float BoulderRadius = 1.8f;
    public const float BoulderFirstSeconds = 1.5f;
    public const float BoulderGapSeconds = 0.3f;
    public const float BoulderFlightSeconds = 1.3f;
    public const float BoulderLaunchHeight = 12f;
    public const float BoulderWallInset = 3f;
    public const int BoulderDamage = 16;
    public const float BoulderKnockbackSpeed = 4f;
    public const float BoulderKnockbackLift = 3f;

    // --- Surge: a wave of magma down a walk ---
    // The walk is marked in SurgeSegmentBlocks segments; the front starts at its gallery end at the clip's impact and
    // takes SurgeSegmentSeconds a segment toward the deck's rim. A segment's front catches grounded targets on it
    // (SurgeMargin past the walk's edge); a jump clears it. From phase 2 the opposite walk surges too.
    public const float SurgeSegmentBlocks = 3f;
    public const float SurgeSegmentSeconds = 0.24f;
    public const float SurgeMargin = 0.4f;
    public const int SurgeDamage = 24;
    public const float SurgeKnockbackSpeed = 4f;
    public const float SurgeKnockbackLift = 6f;
    public const float SurgeBurnScale = 1f;

    // --- Eruption: the deck's round part bursts in order ---
    // Its EruptSectors sectors (well to rim) burst one after another from the focus' own, EruptGapSeconds[phase - 1] apart, the
    // first at the clip's impact; each shows its fill for the last EruptFillSeconds. A burst throws whoever stands in it.
    public const int EruptSectors = 8;
    public static readonly float[] EruptGapSeconds = [0.4f, 0.34f, 0.28f];
    public const float EruptFillSeconds = 0.7f;
    public const float EruptOuterMargin = 0.5f;
    public const int EruptDamage = 22;
    public const float EruptKnockbackSpeed = 2f;
    public const float EruptKnockbackLift = 8f;
    public const float EruptBurnScale = 0.8f;

    // --- Spit: lobbed magma bombs ---
    // SpitBombs bombs, one at each of the spit clip's releases, each lobbed at where a far target stands then and
    // landing SpitFlightSeconds later on a marked disc SpitRadius round.
    public const int SpitBombs = 3;
    public const float SpitFlightSeconds = 1.25f;
    public const float SpitRadius = 1.9f;
    public const int SpitDamage = 14;
    public const float SpitKnockbackSpeed = 3f;
    public const float SpitKnockbackLift = 3f;
    public const float SpitBurnScale = 0.6f;

    // --- The ranged set (MagmaRanged): standing far off is no safer than standing close ---
    // Lance: a jet along a strip from LanceStart out of the body to LanceLength, LanceHalfWidth to either side, toward
    // the farthest target (wall to wall from any bay, so the gallery is in it), as tall as the chamber; LanceFan[phase - 1] of them, LanceFanDegrees apart. Step aside.
    public const float LanceStart = 2f;
    public const float LanceLength = 2f * WorldGenerationConfig.VolcanoChamberRadius;
    public const float LanceHalfWidth = 1.2f;
    public static readonly int[] LanceFan = [1, 1, 3];
    public const float LanceFanDegrees = 14f;
    public const int LanceDamage = 18;
    public const float LanceKnockbackSpeed = 6f;
    public const float LanceKnockbackLift = 3f;
    public const float LanceBurnScale = 0.8f;
    // Barrage: BarrageBombs bombs (the spit's own) in a row along the line to the farthest target, BarrageStepBlocks
    // apart, the middle one on the target. Step aside, not back.
    public const int BarrageBombs = 5;
    public const float BarrageStepBlocks = 2.6f;
    // Geysers: GeyserBursts[phase - 1] times, GeyserGapSeconds apart, a disc GeyserRadius round under each of the
    // GeyserTargets farthest targets where they stand then, bursting GeyserFuseSeconds later. Keep moving. Nobody in
    // the arms' reach for FarPatienceSeconds brings them on by themselves.
    public static readonly int[] GeyserBursts = [3, 4, 5];
    public const float GeyserGapSeconds = 0.6f;
    public const float GeyserFuseSeconds = 1f;
    public const float GeyserRadius = 1.8f;
    public const int GeyserTargets = 3;
    public const int GeyserDamage = 16;
    public const float GeyserKnockbackSpeed = 1.5f;
    public const float GeyserKnockbackLift = 9f;
    public const float GeyserBurnScale = 0.8f;
    public const float FarPatienceSeconds = 9f;

    // --- Breaking the platforms (MagmaBreaks) ---
    // A heavy blow cracks the breakable piece of platform it lands on; the cracks show for BreakCrackSeconds, glowing
    // for the last BreakGlowSeconds of them, before the piece falls, and at most BreakCap[phase - 1] pieces are cracked
    // or gone at once, so there is always ground left to fight on alone. Everything grows back when the fight ends.
    public static readonly int[] BreakCap = [1, 2, 4];
    public const float BreakCrackSeconds = 4f;
    public const float BreakGlowSeconds = 1.5f;
    // With no fight on, the deck grows back DeckMendCells cells every DeckMendSeconds, piece after piece
    // (Simulation/Caves/VolcanoDeck); a piece with more than DeckGoneShare of its cells missing counts as gone when a
    // fight finds it so.
    public const int DeckMendCells = 6;
    public const float DeckMendSeconds = 0.1f;
    public const float DeckGoneShare = 0.5f;

    /// <summary>The index a 1-based phase reads the per-phase tables at.</summary>
    public static int PhaseIndex(int phase) => System.Math.Clamp(phase, 1, 3) - 1;
}
