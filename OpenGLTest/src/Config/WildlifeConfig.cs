using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the animals of the wild (<c>WildlifeManager</c>, the <c>Animal</c> kinds): their own
/// budget beside the hostile mobs', where and how often they spawn, and each species' body, speeds and
/// temper. Speeds are blocks per second (the player runs at <c>PlayerPhysics.BaseSpeed</c>, 8).
/// </summary>
public static class WildlifeConfig
{
    // --- Budget and spawning (MobCaps.WildlifeCap, WildlifeManager) ---
    // Up to WildlifeCap animals live around each player (MobCaps scales it like the hostile cap). Every
    // SpawnIntervalSeconds (sooner the emptier the wild is, MobCaps.WildlifeSpawnHaste) one dry surface
    // column is searched in the SpawnMin..MaxRadiusBlocks ring around a target, the species rolled for its
    // biome and hour (WildlifeSpawnRules); every animal spawns on its own, never in a group.
    // An animal no target keeps in play (MobTargets.OutOfPlay at DespawnRadiusBlocks) fades out; unlike a
    // hostile mob it never despawns for standing idle.
    public const int WildlifeCap = 60;

    // --- The critters' own budget and spawning (MobCaps.CritterCap, CritterSpawner) ---
    // Up to CritterCap critters live around each player, beside the animals and never in their place. Every
    // CritterSpawnIntervalSeconds (sooner the emptier, MobCaps.CritterSpawnHaste) one spot is searched in the
    // CritterSpawnMin..MaxRadiusBlocks ring around a target, nearer than an animal's since a critter is too small
    // to see from far: dry surface ground, or a cave or hell floor around a target standing in one
    // (CritterCave*: any light will do, no critter shuns a torch). A flyer appears
    // CritterAirLiftMin..MaxBlocks over its floor, low enough for a cave.
    public const int CritterCap = 40;
    public const float CritterSpawnIntervalSeconds = 4f;
    public const float CritterSpawnMinRadiusBlocks = 14f;
    public const float CritterSpawnMaxRadiusBlocks = 44f;
    public const int CritterSpawnTries = 8;
    public const float CritterCaveMinRadiusBlocks = 6f;
    public const float CritterCaveMaxRadiusBlocks = 28f;
    public const int CritterCaveSearchHalfHeight = 8;
    public const int CritterCaveScanDepth = 12;
    public const float CritterAirLiftMinBlocks = 0.3f;
    public const float CritterAirLiftMaxBlocks = 1.2f;
    // The rest of a group stands on the first floor found within CritterGroupFloorScanBlocks under a little above
    // the first one's
    public const int CritterGroupFloorScanBlocks = 6;

    // By night LampTurnChance of the surface turns first look for lit ground LampSpawnMin..MaxRadiusBlocks from the
    // target (block light of LampMinBlockLight or more where it would fly, LampSpawnTries columns), where a
    // light-drawn species (WildlifeSpecies.IsLightDrawn) appears, unless LampMaxNearby of it already fly within
    // LampCrowdRadiusBlocks: a lit base draws its moths without filling the critter cap with them.
    public const float LampTurnChance = 0.5f;
    public const float LampSpawnMinRadiusBlocks = 3f;
    public const float LampSpawnMaxRadiusBlocks = 22f;
    public const int LampSpawnTries = 10;
    public const int LampMinBlockLight = 9;
    public const int LampMaxNearby = 6;
    public const float LampCrowdRadiusBlocks = 10f;
    public const float SpawnIntervalSeconds = 5f;
    public const float SpawnMinRadiusBlocks = 36f;
    public const float SpawnMaxRadiusBlocks = 64f;
    public const int SpawnTries = 8;
    public const float DespawnRadiusBlocks = 100f;

    // How likely each species is among the ones a column may spawn (relative weights)
    public const float DeerSpawnWeight = 5f;
    public const float ScorchbackSpawnWeight = 1f;
    public const float BoarSpawnWeight = 3f;
    // The dire boar is the rare one: a lone miniboss among many herds
    public const float DireBoarSpawnWeight = 0.13f;
    // Every boar a player killed since the last dire boar died raises the chance that a natural boar spawn is a dire boar
    // (MinibossOdds): from nothing, half of the cap after DireBoarOddsHalfKills kills, and never past the cap
    public const float DireBoarOddsCap = 0.4f;
    public const float DireBoarOddsHalfKills = 12f;
    public const float CrowSpawnWeight = 0.8f;
    // Dragonflies keep to the waterside: only a column within NearWaterRadiusBlocks of surface water spawns one
    public const float DragonflySpawnWeight = 2f;
    // Crabs keep to the beach: sand or gravel in the shoreline band beside water (WildlifeSpawnRule.Beach)
    public const float CrabSpawnWeight = 4f;

    // A wide beach (Biome.Beach) spawns them on all its sand, each kind at this weight, with gulls between
    public const float BeachCrabSpawnWeight = 7f;
    public const float BeachSeagullSpawnWeight = 2f;
    public const float NearWaterRadiusBlocks = 8f;
    // A flyer appears in the open air AirSpawnLiftMin..MaxBlocks over the ground cell its spawn found
    public const float AirSpawnLiftMinBlocks = 3f;
    public const float AirSpawnLiftMaxBlocks = 6f;

    // --- Flyers that perch (FlyingAnimal) ---
    // With nobody to react to, a flyer stays up for FlyerAirMin..MaxSeconds, then lands when solid ground
    // lies within FlyerLandDropBlocks below it and rests for FlyerPerchMin..MaxSeconds before taking off.
    public const float FlyerAirMinSeconds = 9f;
    public const float FlyerAirMaxSeconds = 22f;
    public const float FlyerPerchMinSeconds = 6f;
    public const float FlyerPerchMaxSeconds = 16f;
    public const float FlyerLandDropBlocks = 8f;
    // A flyer that likes a high perch (FlyingAnimal.ChoosePerchSpot) samples FlyerPerchSamples columns within
    // FlyerPerchSearchRadiusBlocks and heads for the nearest tree top; if it has not landed FlyerPerchSeekSeconds
    // after its air time ran out it gives up and takes any ground.
    public const int FlyerPerchSamples = 20;
    public const float FlyerPerchSearchRadiusBlocks = 14f;
    public const float FlyerPerchSeekSeconds = 10f;
    // It comes in from PerchApproachBlocks over its foothold, takes hold once it is over it within PerchGraspBlocks on the
    // level and eases onto it at PerchSettleRate. Two birds keep PerchSpacingShare of their bodies' widths apart. One whose
    // foothold or ground has been gone for PerchLostSeconds flies off.
    public const float PerchApproachBlocks = 0.8f;
    public const float PerchGraspBlocks = 0.3f;
    public const float PerchSettleRate = 12f;
    public const float PerchSpacingShare = 0.85f;
    public const float PerchLostSeconds = 0.15f;
    // A bird's favorite perch is a wire (PerchFinder.Wire): a seat every WireSeatStepBlocks, WireSeatEndBlocks clear of the
    // connectors, where the line climbs no more than WireSeatMaxSlope, and rather within WireCompanyBlocks of another bird. It
    // faces across the wire, give or take half of WireSeatTurnRadians, and stays WireRestFactor times as long as elsewhere. One that was shocked flees for WireFrightSeconds and for
    // good rests no nearer than WireShyBlocks to any wire, unless it found no other ground for WireShySeekSeconds. Leaving a
    // wire, it minds no other one for WireLeaveSeconds.
    public const float WireSeatStepBlocks = 0.4f;
    public const float WireSeatEndBlocks = 0.8f;
    public const float WireSeatMaxSlope = 0.5f;
    public const float WireCompanyBlocks = 1.5f;
    public const float WireCompanyBonus = 3f;
    public const float WireSeatTurnRadians = 0.6f;
    public const float WireRestFactor = 3f;
    public const float WireFrightSeconds = 4f;
    public const float WireShyBlocks = 4f;
    public const float WireShySeekSeconds = 40f;
    public const float WireLeaveSeconds = 1.5f;

    // --- Sleep (AnimalSleep, Animal.TickSleep) ---
    // A species whose model has a sleep clip sleeps at night. Each animal rolls its own bedtime in
    // SleepNightFactorMin..Max of DayCycle.NightFactor, so a herd lies down one by one through the dusk, and
    // gets up once the night has thinned SleepWakeHysteresis below it. A player a hit could hurt within
    // SleepWakeRangeBlocks wakes it (a sneaking one only within SleepSneakWakeFactor of that), as does any
    // blow; startled awake it stays up SleepRestlessSeconds. It lies down over SleepSettleSeconds and is
    // back on its feet in SleepRiseSeconds.
    public const float SleepNightFactorMin = 0.6f;
    public const float SleepNightFactorMax = 0.95f;
    public const float SleepWakeHysteresis = 0.15f;
    public const float SleepWakeRangeBlocks = 4.5f;
    public const float SleepSneakWakeFactor = 0.4f;
    public const float SleepRestlessSeconds = 12f;
    public const float SleepSettleSeconds = 1.4f;
    public const float SleepRiseSeconds = 0.45f;

    // --- Gaits (Animal.ChooseGait) ---
    // A walker breaks into its run clip above RunGaitFraction of the way from its walk speed to its run
    // speed, and drops back to the walk below RunGaitFallFraction of it, so it never flickers at the edge.
    public const float RunGaitFraction = 0.45f;
    public const float RunGaitFallFraction = 0.3f;

    // --- Deer (Deer) ---
    // Harmless and shy. It lifts its head and watches a player inside DeerAlertRangeBlocks, bolts when
    // one comes within DeerFleeRangeBlocks or hurts it, and keeps running for DeerFleeSeconds, veering up
    // to DeerFleeVeerDegrees off the straight line away so a herd scatters. Left alone it wanders and
    // grazes every DeerGrazeMin..MaxSeconds.
    public const float DeerHeight = 1.5f;
    public const float DeerHalfExtent = 0.4f;
    public const float DeerWalkSpeed = 2.4f;
    // 1.2x the player's sprint (PlayerPhysics.BaseSpeed 8 * SprintMultiplier 1.5 = 12)
    public const float DeerRunSpeed = 14.4f;
    public const float DeerJumpSpeed = 9f;
    public const float DeerShoveSpeed = 3f;
    public const float DeerAlertRangeBlocks = 14f;
    public const float DeerFleeRangeBlocks = 8f;
    public const float DeerFleeSeconds = 4f;
    public const float DeerFleeVeerDegrees = 35f;
    public const float DeerGrazeMinSeconds = 7f;
    public const float DeerGrazeMaxSeconds = 18f;

    // The deer and its kin share its habits (Deer: watch from the alert range, bolt inside the flee range, graze
    // between), each at its own size and pace. A tuning is: height, half width, walk, run, jump, shove, alert range,
    // flee range. The mountain goat keeps to the mountain columns of every land (it jumps like a climber), the snow
    // hare to the taiga and the tundra, the penguin to the tundra's shores (its run is a belly slide).
    public static readonly GrazerTuning DeerTuning = new(DeerHeight, DeerHalfExtent, DeerWalkSpeed, DeerRunSpeed,
        DeerJumpSpeed, DeerShoveSpeed, DeerAlertRangeBlocks, DeerFleeRangeBlocks);
    public static readonly GrazerTuning GoatTuning = new(1.2f, 0.35f, 2.2f, 11f, 12f, 3f, 12f, 6f);
    public static readonly GrazerTuning HareTuning = new(0.45f, 0.2f, 2f, 12f, 8f, 1.5f, 9f, 5f);
    public static readonly GrazerTuning PenguinTuning = new(0.8f, 0.25f, 1.2f, 5f, 5f, 2f, 6f, 3f);
    public const float GoatSpawnWeight = 4f;
    public const float HareSpawnWeight = 3f;
    public const float PenguinSpawnWeight = 4f;

    // The camel: the desert's calm, heavy grazer. It lets a player walk much nearer than a deer before it watches
    // or bolts, is hard to shove, and RestShare of its idle habits are a rest instead of a graze: it folds its legs
    // and lies down by day for GrazerRestMin..MaxSeconds (Animal.Nap). It roams the desert sparsely
    // (CamelSpawnWeight) and far more often by its water (CamelOasisSpawnWeight on a column with surface water near),
    // in small strings of CamelGroupMin..Max.
    public static readonly GrazerTuning CamelTuning = new(2.1f, 0.6f, 1.8f, 9f, 8f, 1.2f, 7f, 3.5f, RestShare: 0.45f);
    public const float CamelSpawnWeight = 1.5f;
    public const float CamelOasisSpawnWeight = 10f;
    public const int CamelGroupMin = 1;
    public const int CamelGroupMax = 3;

    // The cow: the calmest of them, of the forest's clearings and the steppe, in small herds. It lets a player walk right
    // up to it (no flee range) and bolts only when it is hurt or a wild one is milked; it often lies down by day.
    public static readonly GrazerTuning CowTuning = new(1.55f, 0.5f, 1.7f, 8.5f, 8f, 1.2f, 4f, 0f, RestShare: 0.3f);
    public const float CowSpawnWeight = 3.5f;
    public const int CowGroupMin = 2;
    public const int CowGroupMax = 4;

    // The ostrich: the savanna's tall runner, in small flocks. Warier and faster than the deer: it watches and bolts from
    // further off, but still from inside TamingConfig.LureRangeBlocks, so it sees the seeds in a hand before it runs. Its body
    // box ends at its back: the thin neck and the head above it are never held up under a branch.
    public static readonly GrazerTuning OstrichTuning = new(1.75f, 0.45f, 2.2f, 16.5f, 9f, 2f, 18f, 9f);
    public const float OstrichSpawnWeight = 3.5f;
    public const int OstrichGroupMin = 2;
    public const int OstrichGroupMax = 4;

    // The mountain goat of the taiga's ordinary ground, fewer than on the bare mountains it keeps to elsewhere
    public const float GoatTaigaSpawnWeight = 2.5f;

    public const float GrazerRestMinSeconds = 20f;
    public const float GrazerRestMaxSeconds = 50f;

    // --- Scorchback (Scorchback) ---
    // The Charred province's plated beast minds its own business (basking every ScorchbackBaskMin..MaxSeconds)
    // until it is hurt. Then it curls into a ball for ScorchbackAngerSeconds past its last sight of its attacker:
    // a ball takes ScorchbackCurledDamageFactor of a blow and rolls at ScorchbackRollSpeed (faster than a player
    // runs, slower than a sprint), bouncing off what it rolls into with ScorchbackRollRestitution of its speed.
    // Within ScorchbackLaunchRangeBlocks it winds up and throws itself at the target, at most every
    // ScorchbackLaunchCooldownSeconds: up at ScorchbackLaunchLift and forward at the speed that lands on the
    // target, within ScorchbackLaunchMinSpeed..ScorchbackLaunchSpeed. The lunge keeps ScorchbackLaunchRestitution
    // of its speed at each bounce and ends after ScorchbackLaunchMaxBounces bounces, ScorchbackLaunchSeconds, or
    // once it rolls slower than ScorchbackLaunchEndSpeed; only the lunge hurts, ScorchbackRamDamage to each body
    // it touches. At ScorchbackFleeHealthFraction of its health or less it rolls away instead of lunging.
    public const float ScorchbackHeight = 1.7f;
    public const float ScorchbackHalfExtent = 0.8f;
    public const float ScorchbackWalkSpeed = 1.6f;
    public const float ScorchbackJumpSpeed = 8.5f;
    public const float ScorchbackShoveSpeed = 0.5f;
    public const float ScorchbackAngerSeconds = 12f;
    public const float ScorchbackCurledDamageFactor = 0.35f;
    public const float ScorchbackFleeHealthFraction = 0.3f;
    public const float ScorchbackRollSpeed = 9f;
    public const float ScorchbackRollRestitution = 0.25f;
    public const float ScorchbackLaunchRangeBlocks = 11f;
    public const float ScorchbackLaunchCooldownSeconds = 2.5f;
    public const float ScorchbackLaunchLift = 8f;
    public const float ScorchbackLaunchMinSpeed = 7f;
    public const float ScorchbackLaunchSpeed = 18f;
    public const float ScorchbackLaunchRestitution = 0.62f;
    public const int ScorchbackLaunchMaxBounces = 4;
    public const float ScorchbackLaunchSeconds = 3f;
    public const float ScorchbackLaunchEndSpeed = 2.5f;
    public const int ScorchbackRamDamage = 60;
    public const float ScorchbackKnockbackSpeed = 12f;
    public const float ScorchbackKnockbackLift = 6f;
    public const float ScorchbackBaskMinSeconds = 10f;
    public const float ScorchbackBaskMaxSeconds = 24f;

    // --- Boar, dire boar, buffalo and moose (Boar) ---
    // A boar minds its own rooting (every BoarRootMin..MaxSeconds), however close a player comes, until it
    // is hurt. Then it paws the ground (its threat clip)
    // and charges at BoarChargeSpeed, goring whoever is within BoarGoreReach at the clip's impact for
    // BoarGoreDamage, at most every BoarGoreCooldownSeconds. Its anger lasts BoarAngerSeconds past the
    // last moment it saw its target. The dire boar is the same animal oversized, and angry at anyone it
    // notices within DireBoarNoticeRangeBlocks.
    public const float BoarHeight = 1.05f;
    public const float BoarHalfExtent = 0.45f;
    public const float BoarWalkSpeed = 2.2f;
    public const float BoarChargeSpeed = 8.5f;
    public const float BoarJumpSpeed = 8.5f;
    public const float BoarShoveSpeed = 1.5f;
    public const float BoarAngerSeconds = 10f;
    public const float BoarGoreReach = 1.7f;
    public const int BoarGoreDamage = 9;
    public const float BoarGoreCooldownSeconds = 1.6f;
    public const float BoarKnockbackSpeed = 8f;
    public const float BoarKnockbackLift = 4f;
    public const float BoarRootMinSeconds = 8f;
    public const float BoarRootMaxSeconds = 20f;

    public const float DireBoarHeight = 1.75f;
    public const float DireBoarHalfExtent = 0.7f;
    public const float DireBoarWalkSpeed = 2f;
    public const float DireBoarChargeSpeed = 8f;
    public const float DireBoarShoveSpeed = 0.6f;
    public const float DireBoarNoticeRangeBlocks = 20f;
    public const float DireBoarGoreReach = 2.4f;
    public const int DireBoarGoreDamage = 32;
    public const float DireBoarKnockbackSpeed = 13f;
    public const float DireBoarKnockbackLift = 6f;

    // A tuning is: height, half width, walk, charge, shove, gore reach, damage, knockback and its lift, anger seconds
    public static readonly ChargerTuning BoarTuning = new(BoarHeight, BoarHalfExtent, BoarWalkSpeed, BoarChargeSpeed,
        BoarShoveSpeed, BoarGoreReach, BoarGoreDamage, BoarKnockbackSpeed, BoarKnockbackLift, BoarAngerSeconds);
    public static readonly ChargerTuning DireBoarTuning = new(DireBoarHeight, DireBoarHalfExtent, DireBoarWalkSpeed,
        DireBoarChargeSpeed, DireBoarShoveSpeed, DireBoarGoreReach, DireBoarGoreDamage, DireBoarKnockbackSpeed,
        DireBoarKnockbackLift, BoarAngerSeconds, NoticeRangeBlocks: DireBoarNoticeRangeBlocks);

    // The buffalo: the tundra's big shaggy grazer, in small herds. Wronged (hurt, or milked while wild) it charges whoever
    // did it, slower than a sprinting player, and calms down after its anger seconds however near they are.
    public static readonly ChargerTuning BuffaloTuning = new(1.95f, 0.7f, 1.6f, 9f, 0.6f, 2.3f, 18, 12f, 6f, 9f,
        HoldsGrudge: false);
    public const float BuffaloSpawnWeight = 3.5f;
    public const int BuffaloGroupMin = 2;
    public const int BuffaloGroupMax = 4;

    // The moose: the taiga's giant, alone or in twos. It is met less than its weight says, since so tall and wide a body fits on
    // only about a third of the wood's columns (the deer on all of them). It lets everyone be until somebody hurts it
    // or comes within MooseCrowdRangeBlocks: it warns them, and charges whoever is still that near when the warning ends,
    // unless they hold out its food.
    // It calms down like the buffalo. The body box stops at the withers, so the antlers never hold it up under a branch.
    public const float MooseCrowdRangeBlocks = 4.5f;
    public static readonly ChargerTuning MooseTuning = new(2.4f, 0.7f, 1.7f, 9.2f, 0.4f, 3.2f, 24, 14f, 7f, 9f,
        HoldsGrudge: false, NoticeRangeBlocks: MooseCrowdRangeBlocks, WarnsFirst: true);
    public const float MooseSpawnWeight = 3.5f;
    public const int MooseGroupMin = 1;
    public const int MooseGroupMax = 2;

    // --- Crab (Crab) ---
    // A crab wanders the beach sand and ignores everyone until it is hurt. Provoked, it raises its claws once,
    // then scuttles after its attacker at CrabChaseSpeedFactor times its walk and pinches whoever is within
    // CrabPinchReach at the clip's impact for CrabPinchDamage, at most every CrabPinchCooldownSeconds. Its anger
    // lasts CrabAngerSeconds past the last sight of its target.
    public const float CrabHeight = 0.6f;
    public const float CrabHalfExtent = 0.45f;
    public const float CrabWalkSpeed = 1.6f;
    public const float CrabChaseSpeedFactor = 2.2f;
    public const float CrabShoveSpeed = 1.8f;
    public const float CrabAngerSeconds = 8f;
    public const float CrabPinchReach = 1.4f;
    public const int CrabPinchDamage = 4;
    public const float CrabPinchCooldownSeconds = 1.1f;
    public const float CrabKnockbackSpeed = 3f;
    public const float CrabKnockbackLift = 1.5f;

    // --- Crow (Crow) ---
    // A pest in flocks. A player within CrowNoticeRangeBlocks draws it: it circles CrowHoverMin..MaxBlocks
    // over their head and, within CrowSwoopRangeBlocks horizontally with a clear line, swoops at
    // CrowSwoopSpeedFactor of its flight and rakes for CrowStrikeDamage whoever is within CrowStrikeReach of
    // it (in 3D, at the chest) at the impact, every CrowStrikeMin..MaxSeconds. On the ground it pecks an
    // ankle within CrowPeckReach instead, and left alone it pecks the dirt or caws every
    // CrowHabitMin..MaxSeconds. It is not hostile by nature: it only harasses a player who has hurt it, for
    // CrowAngerSeconds after the blow, and none of the above applies before that. Unprovoked it is a thief:
    // a dropped item within CrowThiefRangeBlocks draws it down, and within CrowThiefReach it takes the item,
    // then leaves the next one alone for CrowThiefCooldownSeconds. It prefers to perch in trees.
    public const float CrowHeight = 0.7f;
    public const float CrowHalfExtent = 0.45f;
    public const float CrowShoveSpeed = 4f;
    public const float CrowCruiseSpeed = 7f;
    public const float CrowVerticalSpeed = 5f;
    public const float CrowAcceleration = 9f;
    public const float CrowHoverMinBlocks = 2.5f;
    public const float CrowHoverMaxBlocks = 5f;
    public const float CrowMinClearanceBlocks = 0.4f;
    public const float CrowBobBlocks = 0.2f;
    public const float CrowBobHz = 0.8f;
    public const float CrowNoticeRangeBlocks = 10f;
    public const float CrowSwoopRangeBlocks = 4f;
    public const float CrowSwoopSpeedFactor = 2f;
    public const float CrowStrikeReach = 1.5f;
    public const float CrowPeckReach = 1.3f;
    public const int CrowStrikeDamage = 2;
    public const float CrowStrikeMinSeconds = 4f;
    public const float CrowStrikeMaxSeconds = 8f;
    public const float CrowKnockbackSpeed = 2f;
    public const float CrowKnockbackLift = 1f;
    public const float CrowHabitMinSeconds = 3f;
    public const float CrowHabitMaxSeconds = 8f;
    // Calm in the air (not harassing anyone, not after a prize) a crow holds no height: it falls under
    // CrowGlideGravity until it sinks at CrowGlideSinkSpeed, and below where it is headed it flaps, each flap
    // one play of its flap clip whose downstroke sets its climb to CrowFlapBoostSpeed (a hop of about
    // boost^2 / 2 gravity blocks). It flaps every CrowFlapMin..MaxSeconds, back to back while more than
    // CrowFlapClimbBlocks below its aim.
    public const float CrowGlideSinkSpeed = 0.8f;
    public const float CrowGlideGravity = 8f;
    public const float CrowFlapMinSeconds = 0.8f;
    public const float CrowFlapMaxSeconds = 1.4f;
    public const float CrowFlapBoostSpeed = 4f;
    public const float CrowFlapClimbBlocks = 1f;
    public const float CrowAngerSeconds = 20f;
    /// <summary>How far from a hurt crow its calm flockmates hear it and turn on the attacker too.</summary>
    public const float CrowFlockCallRangeBlocks = 24f;
    public const float CrowThiefRangeBlocks = 16f;
    public const float CrowThiefReach = 0.9f;
    public const float CrowThiefCooldownSeconds = 15f;

    // --- Dragonfly (Dragonfly) ---
    // A man-sized hunter of the waterside. A player within DragonflyNoticeRangeBlocks is prey: it holds
    // DragonflyHoverMin..MaxBlocks over their head and, within DragonflyDartRangeBlocks horizontally with a
    // clear line, darts at DragonflyDartSpeedFactor of its flight and bites for DragonflyBiteDamage whoever
    // is within DragonflyBiteReach at the impact, every DragonflyBiteCooldownSeconds (the first not before
    // DragonflyFirstBiteDelaySeconds).
    public const float DragonflyHeight = 0.9f;
    public const float DragonflyHalfExtent = 0.5f;
    public const float DragonflyShoveSpeed = 2.5f;
    public const float DragonflyCruiseSpeed = 8f;
    public const float DragonflyVerticalSpeed = 6f;
    public const float DragonflyAcceleration = 12f;
    public const float DragonflyHoverMinBlocks = 1.5f;
    public const float DragonflyHoverMaxBlocks = 3.5f;
    public const float DragonflyMinClearanceBlocks = 0.6f;
    public const float DragonflyBobBlocks = 0.3f;
    public const float DragonflyBobHz = 1.2f;
    public const float DragonflyNoticeRangeBlocks = 16f;
    public const float DragonflyDartRangeBlocks = 5f;
    public const float DragonflyDartSpeedFactor = 2.2f;
    public const float DragonflyBiteReach = 1.9f;
    public const int DragonflyBiteDamage = 19;
    public const float DragonflyFirstBiteDelaySeconds = 1f;
    public const float DragonflyBiteCooldownSeconds = 2.2f;
    public const float DragonflyKnockbackSpeed = 6f;
    public const float DragonflyKnockbackLift = 2.5f;
    // --- Corpse bloom (CorpseBloom) ---
    // The jungle's rooted ambusher. A player within BloomWakeRangeBlocks opens it; within BloomTriggerRadiusBlocks
    // with a clear line it spews, off its BloomSpewCooldownSeconds cooldown. The burst reaches BloomBurstRadiusBlocks
    // horizontally and BloomBurstHeightBlocks vertically for BloomBurstDamage and the poison effect, and leaves a
    // cloud of the same reach that poisons whoever stands in it, player or mob, every BloomCloudPulseSeconds for
    // BloomCloudSeconds, thinning as it goes.
    // It shuts BloomCloseDelaySeconds after the last player left its wake range.
    public const float BloomSpawnWeight = 3f;
    public const float BloomHeight = 1.1f;
    public const float BloomHalfExtent = 0.7f;
    public const float BloomWakeRangeBlocks = 8f;
    public const float BloomTriggerRadiusBlocks = 4f;
    public const float BloomBurstRadiusBlocks = 3.5f;
    public const float BloomBurstHeightBlocks = 2f;
    public const int BloomBurstDamage = 36;
    public const float BloomSpewCooldownSeconds = 6f;
    public const float BloomCloudSeconds = 12f;
    public const float BloomCloudPulseSeconds = 1f;
    public const float BloomCloseDelaySeconds = 4f;

    // --- Jungle stalker (JungleStalker, PR-11) ---
    // A big cat that hunts whoever comes within StalkerNoticeRangeBlocks: it creeps up hidden (no health bar until it
    // is revealed: hurt, or after its first pounce), and from StalkerPounceMinBlocks..StalkerPounceRangeBlocks with a
    // clear line crouches for StalkerCrouchSeconds (the tell), then leaps at StalkerPounceSpeed and strikes on landing
    // for StalkerPounceDamage within StalkerStrikeReach, then backs off for StalkerRetreatSeconds before it stalks again.
    public const float StalkerSpawnWeight = 1.6f;
    public const float StalkerHeight = 1.3f;
    public const float StalkerHalfExtent = 0.6f;
    public const float StalkerShoveSpeed = 2f;
    public const float StalkerWalkSpeed = 2.4f;
    public const float StalkerRunSpeed = 6f;
    public const float StalkerJumpSpeed = 8f;
    public const float StalkerNoticeRangeBlocks = 16f;
    public const float StalkerPounceRangeBlocks = 8f;
    public const float StalkerPounceMinBlocks = 2.5f;
    public const float StalkerCrouchSeconds = 0.6f;
    public const float StalkerPounceSpeed = 11f;
    public const float StalkerPounceLift = 5f;
    public const float StalkerStrikeReach = 2.4f;
    public const int StalkerPounceDamage = 53;
    public const float StalkerKnockbackSpeed = 6f;
    public const float StalkerKnockbackLift = 2f;
    public const float StalkerRetreatSeconds = 3f;
    public const float StalkerPounceCooldownSeconds = 5f;

    // --- Fire salamander (FireSalamander) ---
    // The Charred province's sprawling lizard strolls and basks (every SalamanderBaskMin..MaxSeconds) and minds
    // nobody until it is hurt. Then, for SalamanderAngerSeconds past its last sight of its attacker, it hisses once
    // and runs them down at SalamanderRunSpeed (a little slower than a player runs), biting whoever is within
    // SalamanderBiteReach for SalamanderBiteDamage and setting them burning, every SalamanderBiteCooldownSeconds.
    public const float SalamanderSpawnWeight = 2f;
    public const float SalamanderHeight = 0.6f;
    public const float SalamanderHalfExtent = 0.45f;
    public const float SalamanderWalkSpeed = 1.8f;
    public const float SalamanderRunSpeed = 6.5f;
    public const float SalamanderShoveSpeed = 2f;
    public const float SalamanderAngerSeconds = 10f;
    public const float SalamanderBiteReach = 1.6f;
    public const int SalamanderBiteDamage = 56;
    public const float SalamanderBiteCooldownSeconds = 1.4f;
    public const float SalamanderKnockbackSpeed = 5f;
    public const float SalamanderKnockbackLift = 2f;
    public const float SalamanderBaskMinSeconds = 12f;
    public const float SalamanderBaskMaxSeconds = 28f;

    // --- Fire wisp (FireWisp, WildlifeManager) ---
    // A flame spirit that keeps to the lava it rose from. WispSpawnChance of the land spawn turns search the
    // WispSpawnMin..MaxRadiusBlocks ring for a lava surface open to the air within WispSpawnSearchHalfHeight of
    // the player's feet, on the surface or in a cave, never in hell (MobSpawner.TryFindLavaSpawn), and raise one
    // WispSpawnLiftBlocks over it, unless WispMaxPerPool of them already float within WispCrowdRadiusBlocks.
    // It roams within WispRoamRadiusBlocks of that spot (a new point every WispRoamRepickMin..MaxSeconds), holds
    // WispHoverMin..MaxBlocks over whatever lies under it, and never flies farther from it than
    // WispLeashRadiusBlocks. A player within WispGuardRangeBlocks of its home is an intruder: it floats toward
    // them, stopping WispKeepAwayBlocks short, and within WispBoltRangeBlocks casts a firebolt every
    // WispCastCooldownSeconds (the first not before WispFirstCastDelaySeconds). The guard range is the leash plus
    // a little, so stepping back a few blocks ends it. The bolt flies almost straight (WispBoltGravityScale of the
    // throw gravity) at WispBoltSpeed and burns out after WispBoltLifeSeconds, a little past its range; a hit deals
    // WispBoltDamage and WispBoltBurnScale of the burning effect. A wisp that was hurt forgets the wisp charm's
    // truce for WispAngerSeconds and minds anybody within WispAngerRangeBlocks of itself.
    public const float WispSpawnChance = 0.35f;
    public const float WispSpawnMinRadiusBlocks = 10f;
    public const float WispSpawnMaxRadiusBlocks = 56f;
    public const int WispSpawnTries = 12;
    public const int WispSpawnSearchHalfHeight = 20;
    public const float WispSpawnLiftBlocks = 1.6f;
    public const int WispMaxPerPool = 3;
    public const float WispCrowdRadiusBlocks = 14f;
    public const float WispHeight = 0.9f;
    public const float WispHalfExtent = 0.3f;
    public const float WispShoveSpeed = 3f;
    public const float WispCruiseSpeed = 3.2f;
    public const float WispVerticalSpeed = 2.5f;
    public const float WispAcceleration = 5f;
    public const float WispHoverMinBlocks = 1.2f;
    public const float WispHoverMaxBlocks = 2.6f;
    public const float WispMinClearanceBlocks = 0.8f;
    public const float WispBobBlocks = 0.25f;
    public const float WispBobHz = 0.6f;
    public const float WispRoamRadiusBlocks = 4.5f;
    public const float WispRoamRepickMinSeconds = 2.5f;
    public const float WispRoamRepickMaxSeconds = 6f;
    public const float WispLeashRadiusBlocks = 6f;
    public const float WispGuardRangeBlocks = 9f;
    public const float WispKeepAwayBlocks = 4f;
    public const float WispBoltRangeBlocks = 7f;
    public const float WispFirstCastDelaySeconds = 0.8f;
    public const float WispCastCooldownSeconds = 2.4f;
    public const float WispBoltSpeed = 12f;
    public const float WispBoltGravityScale = 0.08f;
    public const float WispBoltLifeSeconds = 0.9f;
    public const int WispBoltDamage = 50;
    public const float WispBoltKnockbackSpeed = 3f;
    public const float WispBoltBurnScale = 0.5f;
    public const float WispAngerSeconds = 12f;
    public const float WispAngerRangeBlocks = 14f;

    // --- Venom spitter (VenomSpitter, PR-11) ---
    // A poison toad that keeps its distance: closer than SpitterKeepAwayBlocks it hops away, farther than
    // SpitterSpitRangeBlocks it hops in, and between them it spits a venom glob (SpitterGlobSpeed, SpitterGlobDamage and
    // venom on a hit) every SpitterSpitCooldownSeconds. A glob that splats on the ground leaves a puddle that poisons
    // whoever stands within SpitterPuddleRadius every SpitterPuddlePulseSeconds for SpitterPuddleSeconds.
    public const float SpitterSpawnWeight = 2f;
    public const float SpitterHeight = 0.8f;
    public const float SpitterHalfExtent = 0.5f;
    public const float SpitterShoveSpeed = 2.5f;
    public const float SpitterWalkSpeed = 2.6f;
    public const float SpitterNoticeRangeBlocks = 14f;
    public const float SpitterKeepAwayBlocks = 5f;
    public const float SpitterSpitRangeBlocks = 12f;
    public const float SpitterSpitCooldownSeconds = 2.6f;
    public const float SpitterGlobSpeed = 13f;
    public const int SpitterGlobDamage = 34;
    public const float SpitterPuddleRadius = 1.6f;
    public const float SpitterPuddleHeight = 1.5f;
    public const float SpitterPuddleSeconds = 6f;
    public const float SpitterPuddlePulseSeconds = 1f;

    // --- Giant centipede (Centipede) ---
    // A long hunter: a player within CentipedeNoticeRangeBlocks is prey, run down at CentipedeWalkSpeed and bitten
    // with the chest within CentipedeBiteReach of the head for CentipedeBiteDamage and venom, every
    // CentipedeBiteCooldownSeconds. The simulated body is its head, a cube of CentipedeBodySize that crawls over
    // floors, walls and ceilings like a spider's (CrawlDrive).
    // Rare on the surface: its home is the underground jungle (InsectSpawns).
    public const float CentipedeSpawnWeight = 0.3f;
    public const float CentipedeBodySize = 0.7f;
    public const float CentipedeShoveSpeed = 2f;
    public const float CentipedeWalkSpeed = 3.6f;
    public const float CentipedeNoticeRangeBlocks = 14f;
    public const float CentipedeBiteReach = 1.8f;
    public const int CentipedeBiteDamage = 41;
    public const float CentipedeBiteCooldownSeconds = 1.8f;
    public const float CentipedeKnockbackSpeed = 4f;
    public const float CentipedeKnockbackLift = 1.5f;
    // The body trails the head along the path it took (CentipedeSpine), remembered every
    // CentipedeTrailSpacingBlocks. At full speed the head turns no tighter than a circle of
    // CentipedeTurnRadiusBlocks, so the body sweeps round instead of doubling back on itself.
    public const float CentipedeTurnRadiusBlocks = 0.8f;
    public const float CentipedeTrailSpacingBlocks = 0.1f;

    // --- Sea life (AquaticAnimal: Fish, Shark, Jellyfish) ---
    // Swimmers fly the shared flight rules through water (Mob.Swims, RiggedMob.Fly): each kind's hover band is
    // the height it keeps over the seabed, capped under the surface. They spawn in water only
    // (MobSpawner.TryFindWaterSpawn): a ring turn near the sea (SeaSpawnChance of the turns, when a player is
    // within SeaSpawnNearBlocks of surface water) picks the kind whose rule fits the column's water depth.
    // Out of water a swimmer falls, flops (fish) and loses BeachedDamage every BeachedDamageIntervalSeconds; a flop
    // hops toward the nearest water within FlopWaterSearchBlocks at FlopTowardWaterSpeed. A body only counts as out
    // of water when neither its center's cell nor its belly's holds fluid, so one floating at the surface swims on.
    // Shallows (SwimDepth): water shallower than a kind's body height plus SwimDepthMarginBlocks is a wall to a
    // swimmer, and one that finds itself in such water swims to the nearest column deep enough within
    // ShallowsEscapeRadiusBlocks (searched again every ShallowsEscapeRepathSeconds). A spawn needs that depth too.
    public const float SeaSpawnChance = 0.5f;
    public const float SeaSpawnNearBlocks = 40f;
    public const int SeaSpawnTries = 24;
    public const float SeaSpawnMinRadiusBlocks = 14f;
    public const float SeaSpawnMaxRadiusBlocks = 40f;
    public const int SchoolMinSize = 3;
    public const int SchoolMaxSize = 5;
    public const float SchoolSpreadBlocks = 2.5f;
    public const int BeachedDamage = 1;
    public const float BeachedDamageIntervalSeconds = 2.5f;
    public const float FlopMinSeconds = 0.6f;
    public const float FlopMaxSeconds = 1.6f;
    public const float FlopHopSpeed = 3.2f;
    public const float FlopSideSpeed = 1.2f;
    public const float FlopTowardWaterSpeed = 2.6f;
    public const int FlopWaterSearchBlocks = 4;
    public const float SwimDepthMarginBlocks = 0.6f;
    public const int ShallowsEscapeRadiusBlocks = 8;
    public const float ShallowsEscapeRepathSeconds = 1f;

    // Fish (Cod, Salmon, Tuna): neutral. A threat within FishDartRangeBlocks (FishAlarmFactor times that for
    // FishAlarmSeconds after a blow) sends it fleeing on its dart clip at FishDartSpeedFactor of its cruise; a player
    // in the water splashes, alarming it from FishSwimmerAlertFactor times as far. A threat scares a fish off a lure
    // drawing it, and it shuns lures FishScaredOffLureSeconds after. A school follows its first fish at a
    // SchoolSpreadBlocks offset.
    public const float FishDartRangeBlocks = 5f;
    public const float FishSwimmerAlertFactor = 2.2f;
    public const float FishScaredOffLureSeconds = 8f;
    public const float FishAlarmFactor = 2.5f;
    public const float FishAlarmSeconds = 4f;
    public const float FishDartSpeedFactor = 2.4f;
    public const float FishFleeBlocks = 10f;
    public const float FishVerticalSpeed = 1.6f;
    public const float FishAcceleration = 3f;
    public const float FishMinClearanceBlocks = 0.3f;
    public const float FishBobBlocks = 0.15f;
    public const float FishBobHz = 0.4f;
    public const float FishShoveSpeed = 1.5f;

    public const float CodSpawnWeight = 4f;
    public const float CodHeight = 0.44f;
    public const float CodHalfExtent = 0.22f;
    public const float CodCruiseSpeed = 2.4f;
    public const float CodHoverMinBlocks = 0.5f;
    public const float CodHoverMaxBlocks = 6f;
    public const int CodMinWaterDepthBlocks = 3;

    public const float SalmonSpawnWeight = 3f;
    public const float SalmonHeight = 0.5f;
    public const float SalmonHalfExtent = 0.22f;
    public const float SalmonCruiseSpeed = 2.8f;
    public const float SalmonHoverMinBlocks = 0.5f;
    public const float SalmonHoverMaxBlocks = 8f;
    public const int SalmonMinWaterDepthBlocks = 3;

    public const float TunaSpawnWeight = 2f;
    public const float TunaHeight = 0.94f;
    public const float TunaHalfExtent = 0.5f;
    public const float TunaCruiseSpeed = 3.8f;
    public const float TunaHoverMinBlocks = 2f;
    public const float TunaHoverMaxBlocks = 14f;
    public const int TunaMinWaterDepthBlocks = 8;

    // Shark: hostile. A player within SharkNoticeRangeBlocks is prey: it charges at SharkChargeSpeedFactor of its
    // cruise on its charge clip and, within SharkBiteReach of their chest in 3D and off its cooldown, plays bite;
    // the impact event lands SharkBiteDamage. It lunges at SharkLungeSpeedFactor while the bite clip plays.
    public const float SharkSpawnWeight = 0.6f;
    public const float SharkHeight = 1.31f;
    public const float SharkHalfExtent = 0.88f;
    public const float SharkShoveSpeed = 1f;
    public const float SharkCruiseSpeed = 3f;
    public const float SharkVerticalSpeed = 2.2f;
    public const float SharkAcceleration = 2.2f;
    public const float SharkHoverMinBlocks = 2f;
    public const float SharkHoverMaxBlocks = 12f;
    public const float SharkMinClearanceBlocks = 0.5f;
    public const float SharkBobBlocks = 0.2f;
    public const float SharkBobHz = 0.2f;
    public const int SharkMinWaterDepthBlocks = 8;
    public const float SharkNoticeRangeBlocks = 18f;
    public const float SharkChargeSpeedFactor = 2.2f;
    public const float SharkLungeSpeedFactor = 1.6f;
    public const float SharkBiteReach = 2.8f;
    public const int SharkBiteDamage = 20;
    public const float SharkBiteCooldownSeconds = 1.6f;
    public const float SharkKnockbackSpeed = 4f;
    public const float SharkKnockbackLift = 1f;

    // Jellyfish: neutral and never chasing. It drifts at JellyfishDriftSpeed; a player (or mob) within
    // JellyfishStingReach in 3D of its bell and off its cooldown makes it play sting, and the impact event stings
    // everyone still in reach for JellyfishStingDamage and the venom effect.
    public const float JellyfishSpawnWeight = 2f;
    public const float JellyfishHeight = 1.25f;
    public const float JellyfishHalfExtent = 0.31f;
    public const float JellyfishShoveSpeed = 0.8f;
    public const float JellyfishDriftSpeed = 0.7f;
    public const float JellyfishVerticalSpeed = 0.5f;
    public const float JellyfishAcceleration = 1.2f;
    public const float JellyfishHoverMinBlocks = 2f;
    public const float JellyfishHoverMaxBlocks = 16f;
    public const float JellyfishMinClearanceBlocks = 0.5f;
    public const float JellyfishBobBlocks = 0.35f;
    public const float JellyfishBobHz = 0.25f;
    public const int JellyfishMinWaterDepthBlocks = 5;
    public const float JellyfishStingReach = 1.6f;
    public const int JellyfishStingDamage = 4;
    public const float JellyfishStingCooldownSeconds = 2.5f;
    public const float JellyfishKnockbackSpeed = 1.5f;
    public const float JellyfishKnockbackLift = 0.5f;

    // --- Sky jellyfish (SkyJellyfish, WildlifeManager) ---
    // A cloud-white giant of the sky islands, twice a player's height, that harms nobody and carries whoever
    // stands on its bell (its entity file's "platform" flag). It never holds a height. It glides: it sinks at
    // SkyJellySinkSpeed (eased in by SkyJellySettleGravity) while it drifts at SkyJellyDriftSpeed toward its
    // wander point, kept within SkyJellyRoamRadiusBlocks of where it spawned. Once it has sunk below where it is
    // headed, or SkyJellyGlideMin..MaxSeconds have passed, it pulses: at the pulse clip's thrust event its
    // tentacles throw it upward at SkyJellyThrustSpeed, which SkyJellyThrustDrag wears down to a slow float up at
    // SkyJellyRiseSpeed that lasts SkyJellyFloatMin..MaxSeconds before the next glide. It stays between
    // SkyJellyRoamDropBlocks under and SkyJellyRoamRiseBlocks over its spawn height (under the band it pulses at
    // once, over it it only glides), and SkyJellyHoverMin..MaxBlocks over any ground under it. A blow makes it
    // pulse away at once. A sky turn of the wildlife spawner (a player in the sky band) raises one
    // SkyJellySpawnLiftMin..MaxBlocks over an island top found like a sky mob's, unless SkyJellyMaxNearby of them
    // already drift within SkyJellyCrowdRadiusBlocks of that player (the spawn ring plus the roam radius, so every
    // one raised around a standing player keeps counting).
    // A body landing on its bell sets the bell wobbling, for show only (SkyJellyfish.LandedOn): a spring of
    // SkyJellyBounceFrequency Hz and SkyJellyBounceDamping kicked by SkyJellyBounceKick (shares of the bell's
    // height per second) for a landing at SkyJellyBounceFullSpeed or faster, never less than
    // SkyJellyBounceMinShare of that. The spring's value squashes the bell's height by that share, bulges its
    // width by SkyJellyBounceBulge of it and dips it SkyJellyBounceDipBlocks per unit; under
    // SkyJellyBounceRestEpsilon it is at rest. The full kick peaks near 4% of squash.
    public const float SkyJellyBounceFrequency = 1.7f;
    public const float SkyJellyBounceDamping = 0.3f;
    public const float SkyJellyBounceKick = 0.65f;
    public const float SkyJellyBounceFullSpeed = 12f;
    public const float SkyJellyBounceMinShare = 0.35f;
    public const float SkyJellyBounceBulge = 0.5f;
    public const float SkyJellyBounceDipBlocks = 0.8f;
    public const float SkyJellyBounceRestEpsilon = 5e-4f;
    public const float SkyJellyHeight = 3.75f;
    public const float SkyJellyHalfExtent = 0.75f;
    public const float SkyJellyShoveSpeed = 0.3f;
    public const float SkyJellyDriftSpeed = 0.9f;
    public const float SkyJellyVerticalSpeed = 1.2f;
    public const float SkyJellyAcceleration = 0.9f;
    public const float SkyJellyHoverMinBlocks = 3f;
    public const float SkyJellyHoverMaxBlocks = 14f;
    public const float SkyJellyMinClearanceBlocks = 1f;
    public const float SkyJellySinkSpeed = 0.45f;
    public const float SkyJellySettleGravity = 0.6f;
    public const float SkyJellyRiseSpeed = 0.5f;
    public const float SkyJellyThrustSpeed = 5f;
    public const float SkyJellyThrustDrag = 5f;
    public const float SkyJellyFloatMinSeconds = 3f;
    public const float SkyJellyFloatMaxSeconds = 7f;
    public const float SkyJellyGlideMinSeconds = 8f;
    public const float SkyJellyGlideMaxSeconds = 16f;
    public const float SkyJellyRoamDropBlocks = 6f;
    public const float SkyJellyRoamRiseBlocks = 10f;
    public const float SkyJellyRoamRadiusBlocks = 28f;
    public const float SkyJellySpawnMinRadiusBlocks = 20f;
    public const float SkyJellySpawnMaxRadiusBlocks = 64f;
    public const int SkyJellySpawnTries = 16;
    public const int SkyJellySpawnSearchHalfHeight = 24;
    public const int SkyJellySpawnScanDepth = 24;
    public const float SkyJellySpawnLiftMinBlocks = 4f;
    public const float SkyJellySpawnLiftMaxBlocks = 12f;
    public const int SkyJellyMaxNearby = 3;
    public const float SkyJellyCrowdRadiusBlocks = SkyJellySpawnMaxRadiusBlocks + SkyJellyRoamRadiusBlocks + 4f;

    // --- Critters (FlyingCritter: Firefly, Butterfly; Critter: Beetle, Frog) ---
    // The small life of the wild: one hit point, never noticing anybody, never a champion. Each keeps its own hours
    // (WildlifeSpawnRule.Hours: fireflies by night, butterflies and beetles by day, frogs at any hour) and fades out
    // when they end. A spawn turn that picks one places a group of CritterGroupMin..Max of it within
    // CritterGroupSpreadBlocks. Their models are authored four times too big and drawn at the entity file's scale;
    // every size below is the drawn body's own (the critter classes divide the model's scale out).
    public const float CritterGroupSpreadBlocks = 3f;
    public const float CritterShoveSpeed = 0.5f;
    // A step squashes a critter of the ground no taller than CritterSquashMaxHeight (WildlifeSpecies.IsSquashable:
    // the beetles and snails, never a frog or a shell crab): the feet of a player moving at CritterSquashMinSpeed or faster (or coming down that
    // fast), neither sneaking nor flying, over its center and within CritterSquashSlackBlocks of its height
    // (MobTargets.StepsOn).
    public const float CritterSquashMaxHeight = 0.16f;
    public const float CritterSquashMinSpeed = 1f;
    public const float CritterSquashSlackBlocks = 0.3f;

    public const float FireflySpawnWeight = 5f;
    /// <summary>The firefly's weight in the underground jungle, beside the cave bat's.</summary>
    public const float FireflyUnderJungleSpawnWeight = 12f;
    public const int FireflyGroupMin = 4;
    public const int FireflyGroupMax = 9;
    public const float FireflyHeight = 0.12f;
    public const float FireflyHalfExtent = 0.08f;
    public const float FireflyCruiseSpeed = 1.1f;
    public const float FireflyVerticalSpeed = 0.9f;
    public const float FireflyAcceleration = 2.5f;
    public const float FireflyHoverMinBlocks = 0.6f;
    public const float FireflyHoverMaxBlocks = 2.6f;
    public const float FireflyMinClearanceBlocks = 0.3f;
    public const float FireflyBobBlocks = 0.3f;
    public const float FireflyBobHz = 0.5f;
    // The ember fly (Firefly's other species) of hell's magma caverns: bigger swarms that rise high, like sparks
    public const float EmberFlySpawnWeight = 5f;
    public const int EmberFlyGroupMin = 5;
    public const int EmberFlyGroupMax = 10;
    public const float EmberFlyCruiseSpeed = 1.4f;
    public const float EmberFlyVerticalSpeed = 1.8f;
    public const float EmberFlyHoverMinBlocks = 1f;
    public const float EmberFlyHoverMaxBlocks = 5f;
    public const float EmberFlyBobBlocks = 0.5f;
    public const float EmberFlyBobHz = 0.8f;

    public const float ButterflySpawnWeight = 4f;
    public const int ButterflyGroupMin = 1;
    public const int ButterflyGroupMax = 3;
    public const float ButterflyHeight = 0.1f;
    public const float ButterflyHalfExtent = 0.14f;
    public const float ButterflyCruiseSpeed = 1.8f;
    public const float ButterflyVerticalSpeed = 1.4f;
    public const float ButterflyAcceleration = 5f;
    public const float ButterflyHoverMinBlocks = 0.5f;
    public const float ButterflyHoverMaxBlocks = 3f;
    public const float ButterflyMinClearanceBlocks = 0.3f;
    public const float ButterflyBobBlocks = 0.45f;
    public const float ButterflyBobHz = 2.2f;

    public const float BeetleSpawnWeight = 2f;
    public const int BeetleGroupMin = 1;
    public const int BeetleGroupMax = 2;
    public const float BeetleHeight = 0.15f;
    public const float BeetleHalfExtent = 0.12f;
    public const float BeetleWalkSpeed = 0.6f;
    public const float BeetleJumpSpeed = 4f;
    // The beetle's kin (Beetle): the scarab of the desert and its echo caves, the cinder beetle of the Charred land
    // and the magma caves (the big one), the dung beetle of the savanna (slowed by its ball) and the tiny ladybug of
    // the woods and the jungle
    public const float ScarabSpawnWeight = 2f;
    public const float ScarabCaveSpawnWeight = 3f;
    public const float CinderBeetleSpawnWeight = 3f;
    public const float CinderBeetleCaveSpawnWeight = 4f;
    public const float DungBeetleSpawnWeight = 2f;
    public const float LadybugSpawnWeight = 3f;
    public const float CinderBeetleHeight = 0.19f;
    public const float CinderBeetleHalfExtent = 0.15f;
    public const float LadybugHeight = 0.07f;
    public const float LadybugHalfExtent = 0.06f;
    public const float LadybugWalkSpeed = 0.9f;
    public const float DungBeetleWalkSpeed = 0.45f;

    public const float FrogSpawnWeight = 3f;
    public const int FrogGroupMin = 1;
    public const int FrogGroupMax = 3;
    public const float FrogHeight = 0.18f;
    public const float FrogHalfExtent = 0.14f;
    public const float FrogWalkSpeed = 1.3f;
    // The dart frog (Frog's other species) of the jungle: its skin puts venom, for DartFrogVenomScale of the effect's
    // time, on whoever walks into it barefoot (IMobTarget.FeetCovered spares them) or strikes it bare-handed (gloves
    // spare them, as does a blade)
    public const float DartFrogSpawnWeight = 2f;
    public const float DartFrogVenomScale = 0.6f;

    // --- Bats (Bat: the bat of the surface nights, the cave bat) ---
    // A bat never lands: it jinks about, making for a new point within BatJinkBlocks every BatJinkMin..MaxSeconds.
    // The cave bat roosts: after BatFlightMin..MaxSeconds on the wing it looks straight up, BatRoostScanBlocks, for a
    // ceiling whose air is darker than BatWakeBlockLight (retrying every BatRoostRetrySeconds), flies to
    // BatRoostGapBlocks under it and, within BatRoostReach of the spot (and BatRoostSettleBlocks under it, as near as
    // a flyer gets to a ceiling), hangs, drawing itself up at BatRoostSettleRate. Hanging, it checks the light every
    // BatRoostCheckSeconds; light, a blow, or whoever a hit could hurt within BatWakeRangeBlocks bursts it into flight.
    public const float BatHeight = 0.3f;
    public const float BatHalfExtent = 0.2f;
    public const float BatCruiseSpeed = 4.5f;
    public const float BatVerticalSpeed = 3.5f;
    public const float BatAcceleration = 14f;
    public const float BatHoverMinBlocks = 1.5f;
    public const float BatHoverMaxBlocks = 5f;
    public const float BatMinClearanceBlocks = 0.3f;
    public const float BatBobBlocks = 0.05f;
    public const float BatBobHz = 1.5f;
    public const float BatJinkMinSeconds = 0.4f;
    public const float BatJinkMaxSeconds = 1.1f;
    public const float BatJinkBlocks = 5f;
    public const float BatFlightMinSeconds = 6f;
    public const float BatFlightMaxSeconds = 14f;
    public const int BatRoostScanBlocks = 10;
    public const float BatRoostGapBlocks = 0.06f;
    public const float BatRoostReach = 0.35f;
    public const float BatRoostSettleBlocks = 0.8f;
    public const float BatRoostSettleRate = 6f;
    public const float BatRoostRetrySeconds = 2f;
    public const float BatRoostCheckSeconds = 0.5f;
    public const int BatWakeBlockLight = 6;
    public const float BatWakeRangeBlocks = 5f;
    public const float BatSpawnWeight = 2f;
    public const float CaveBatSpawnWeight = 3f;
    public const int BatGroupMin = 1;
    public const int BatGroupMax = 3;
    public const int CaveBatGroupMin = 3;
    public const int CaveBatGroupMax = 6;

    // --- Hummingbird (Hummingbird, NectarVisit) ---
    // It holds a point for NectarDwellMin..MaxSeconds, then darts to the next: NectarHoverLiftBlocks over the base
    // of a flower in bloom (a block with `nectar`) within NectarRangeBlocks (NectarRangeUpBlocks up or down), or,
    // with none about, a point within NectarIdleDartBlocks. The body goes with the model's scale (hummingbird.json).
    public const float HummingbirdHeight = 0.3f;
    public const float HummingbirdHalfExtent = 0.25f;
    public const float HummingbirdCruiseSpeed = 6f;
    public const float HummingbirdVerticalSpeed = 4f;
    public const float HummingbirdAcceleration = 30f;
    public const float HummingbirdHoverMinBlocks = 0.8f;
    public const float HummingbirdHoverMaxBlocks = 2.5f;
    public const float HummingbirdMinClearanceBlocks = 0.3f;
    public const float HummingbirdBobBlocks = 0.04f;
    public const float HummingbirdBobHz = 2f;
    public const float HummingbirdSpawnWeight = 3f;
    public const int HummingbirdGroupMin = 1;
    public const int HummingbirdGroupMax = 2;
    public const float NectarDwellMinSeconds = 1.5f;
    public const float NectarDwellMaxSeconds = 4f;
    public const int NectarRangeBlocks = 8;
    public const int NectarRangeUpBlocks = 4;
    public const float NectarHoverLiftBlocks = 1.1f;
    public const float NectarIdleDartBlocks = 4f;

    // --- Wind seed (WindSeed: the sky meadows' drifting seed) ---
    public const float WindSeedHeight = 0.25f;
    public const float WindSeedHalfExtent = 0.1f;
    public const float WindSeedCruiseSpeed = 0.8f;
    public const float WindSeedVerticalSpeed = 0.4f;
    public const float WindSeedAcceleration = 1f;
    public const float WindSeedHoverMinBlocks = 1.5f;
    public const float WindSeedHoverMaxBlocks = 6f;
    public const float WindSeedMinClearanceBlocks = 0.5f;
    public const float WindSeedBobBlocks = 0.4f;
    public const float WindSeedBobHz = 0.25f;
    public const float WindSeedSpawnWeight = 4f;
    public const int WindSeedGroupMin = 3;
    public const int WindSeedGroupMax = 7;

    // --- Squirrel (Squirrel, TrunkClimb) ---
    // Whoever a hit could hurt within SquirrelSpookRangeBlocks spooks it for SquirrelSpookSeconds (again while they
    // stay): it runs at SquirrelDartFactor times its walk for the foot of the nearest trunk within TrunkSearchBlocks
    // (a column of TrunkMinHeightBlocks of tree wood), and within SquirrelTrunkReachBlocks of the bark goes up it at
    // SquirrelClimbSpeed, at most SquirrelClimbBlocks, clinging TrunkClingGapBlocks off the bark. Once the fright is
    // over it clings SquirrelClingMin..MaxSeconds more and comes down. SquirrelAcornChance of the frights shake an
    // acorn out of it, at most one roll per SquirrelAcornCooldownSeconds; SquirrelSuspiciousShare of the acorns are
    // suspicious ones, which grow a forest ent.
    public const float SquirrelHeight = 0.3f;
    public const float SquirrelHalfExtent = 0.16f;
    public const float SquirrelWalkSpeed = 1.8f;
    public const float SquirrelDartFactor = 3f;
    public const float SquirrelSpookRangeBlocks = 5f;
    public const float SquirrelSpookSeconds = 2.5f;
    public const float SquirrelClimbSpeed = 3.5f;
    public const float SquirrelClimbBlocks = 5f;
    public const float SquirrelTrunkReachBlocks = 0.3f;
    public const float SquirrelClingMinSeconds = 3f;
    public const float SquirrelClingMaxSeconds = 8f;
    public const float SquirrelAcornChance = 0.25f;
    public const float SquirrelAcornCooldownSeconds = 30f;
    public const float SquirrelSuspiciousShare = 0.2f;
    public const float SquirrelSpawnWeight = 2f;
    public const int SquirrelGroupMin = 1;
    public const int SquirrelGroupMax = 2;
    public const int TrunkSearchBlocks = 8;
    public const int TrunkMinHeightBlocks = 3;
    public const float TrunkClingGapBlocks = 0.03f;

    // --- Earthworm (Earthworm) ---
    // EarthwormChance of the mined blocks whose file says `worms` (dirt, grass) turn up a worm in the hole, when
    // solid ground lies under it. It wriggles about at EarthwormWalkSpeed and is gone once more than
    // EarthwormLeashBlocks from where it surfaced. Killed, it drops the worm item.
    public const float EarthwormChance = 0.12f;
    public const float EarthwormLeashBlocks = 2f;
    public const float EarthwormHeight = 0.06f;
    public const float EarthwormHalfExtent = 0.1f;
    public const float EarthwormWalkSpeed = 0.35f;

    // --- Tumbleweed (Tumbleweed) ---
    // The wind (Wind.Direction, told to every animal by the manager) rolls it at TumbleweedRollSpeed; it bounces off
    // what it meets with TumbleweedRestitution and hops a step at TumbleweedHopSpeed. Windy is a storm: weather whose
    // Storm part is WindyStormLevel or more. Then it comes at TumbleweedStormSpeed, and rolling at
    // TumbleweedRamMinSpeed or faster the first player or mob it touches takes TumbleweedDamageMin..Max (and a shove
    // of TumbleweedKnockbackSpeed) and the weed breaks on it.
    public const float WindyStormLevel = 0.25f;
    public const float TumbleweedSize = 0.7f;
    public const float TumbleweedRollSpeed = 1.6f;
    public const float TumbleweedStormSpeed = 6f;
    public const float TumbleweedRamMinSpeed = 3f;
    public const float TumbleweedRestitution = 0.5f;
    public const float TumbleweedHopSpeed = 6.5f;
    public const float TumbleweedShoveSpeed = 3f;
    public const int TumbleweedDamageMin = 1;
    public const int TumbleweedDamageMax = 2;
    public const float TumbleweedKnockbackSpeed = 2.5f;
    public const float TumbleweedSpawnWeight = 2f;
    public const int TumbleweedGroupMin = 1;
    public const int TumbleweedGroupMax = 3;

    // --- Water strider (WaterStrider) ---
    // It skates the water in jerks: a stroke of StriderStrokeSeconds at half StriderStrokeSpeed (a walker afloat
    // paddles at half its walk), then a glide of StriderGlideMin..MaxSeconds; no stroke where the water does not
    // reach StriderProbeBlocks ahead. WaterTurnChance of the surface critter turns look for open water near the
    // target first, for the species of the water's surface (CritterSpawnRules.WaterSurface).
    public const float StriderHeight = 0.06f;
    public const float StriderHalfExtent = 0.12f;
    public const float StriderStrokeSpeed = 6f;
    public const float StriderStrokeSeconds = 0.18f;
    public const float StriderGlideMinSeconds = 0.5f;
    public const float StriderGlideMaxSeconds = 1.8f;
    public const float StriderProbeBlocks = 0.9f;
    public const float StriderSpawnWeight = 1f;
    public const int StriderGroupMin = 2;
    public const int StriderGroupMax = 5;
    public const float WaterTurnChance = 0.2f;

    // --- Shy birds (Bird: the owl, the seagull, the parrot) ---
    // Each flies about and perches like any FlyingAnimal (in a tree when its tuning says so). Whoever a hit could hurt
    // within its flee range puts it to flight: it heads BirdFleeLeadBlocks straight away from them at
    // BirdFleeSpeedFactor of its cruise; a blow has it flee anybody within BirdAlarmRangeBlocks for BirdAlarmSeconds.
    // A thief (a thief range above 0: the seagull) goes for a loose item that far off, takes it within
    // BirdThiefReach and leaves the next alone for BirdThiefCooldownSeconds. A floater (a paddle speed above 0: the
    // duck) comes down on open water when some is near and paddles about there at that speed. A tuning is: height,
    // half width, flight (cruise, vertical, acceleration, hover min, hover max, clearance, bob, bob hz), flee range,
    // tree perch, wire perch, thief range, paddle speed. A wildlife turn that picks a species with a group above 1 (the parrot's pair) places the rest of the
    // group within CompanySpreadBlocks of the first.
    public const float BirdFleeSpeedFactor = 1.4f;
    public const float BirdFleeLeadBlocks = 10f;
    public const float BirdAlarmSeconds = 8f;
    public const float BirdAlarmRangeBlocks = 14f;
    public const float BirdShoveSpeed = 4f;
    public const float BirdThiefReach = 0.9f;
    public const float BirdThiefCooldownSeconds = 20f;
    public static readonly BirdTuning OwlTuning =
        new(0.7f, 0.35f, new FlightTuning(5f, 4f, 8f, 3f, 6f, 0.4f, 0.12f, 0.6f), 6f, TreePerch: true);
    public static readonly BirdTuning SeagullTuning =
        new(0.55f, 0.35f, new FlightTuning(7.5f, 5f, 9f, 3f, 7f, 0.4f, 0.2f, 0.7f), 7f, TreePerch: false,
            ThiefRangeBlocks: 14f);
    public static readonly BirdTuning DuckTuning =
        new(0.45f, 0.3f, new FlightTuning(6.5f, 4.5f, 9f, 2.5f, 5f, 0.4f, 0.15f, 0.8f), 6f, TreePerch: false,
            WirePerch: false, PaddleSpeed: 1.6f);
    public static readonly BirdTuning ParrotTuning =
        new(0.5f, 0.3f, new FlightTuning(6.5f, 5f, 9f, 2.5f, 5f, 0.4f, 0.15f, 0.9f), 6f, TreePerch: true);
    public const float OwlSpawnWeight = 0.5f;
    public const float SeagullSpawnWeight = 1f;
    public const float ParrotSpawnWeight = 0.8f;
    public const float DuckSpawnWeight = 1f;
    public const int DuckGroupMin = 2;
    public const int DuckGroupMax = 4;
    public const int ParrotGroupMin = 2;
    public const int ParrotGroupMax = 2;
    public const int CompanySpreadBlocks = 3;

    // --- Rats (Rat: the cave rat and the plague rat; hostile) ---
    // A rat notices whoever a hit could hurt within RatNoticeRangeBlocks, runs in at RatRunSpeed, bites within
    // RatBiteReach (RatBiteDamageMin..Max, every RatBiteCooldownSeconds) and backs off for RatRetreatSeconds before
    // it comes again. The plague rat is PlagueRatSizeFactor the size, deals PlagueRatFactor times the damage (its
    // entity file gives it that many times the health) and its bite leaves the plague.
    // Spawning: RatSpawnChance of the wildlife turns round a target standing underground search a dark cave floor
    // RatSpawnMin..MaxRadiusBlocks off for a pack of RatPackMin..Max, while the hostile cap has room. From depth tier
    // PlagueRatMinTier down, PlagueRatChance of the packs are led by a plague rat (or are one alone).
    public const float RatHeight = 0.32f;
    public const float RatHalfExtent = 0.2f;
    public const float RatWalkSpeed = 2f;
    public const float RatRunSpeed = 6.5f;
    public const float RatShoveSpeed = 2f;
    public const float RatNoticeRangeBlocks = 11f;
    public const float RatBiteReach = 1.3f;
    public const int RatBiteDamageMin = 3;
    public const int RatBiteDamageMax = 6;
    public const float RatBiteCooldownSeconds = 1.2f;
    public const float RatRetreatSeconds = 0.9f;
    public const float RatKnockbackSpeed = 2f;
    public const float PlagueRatSizeFactor = 1.25f;
    public const int PlagueRatFactor = 2;
    public const float RatSpawnChance = 0.5f;
    public const float RatSpawnMinRadiusBlocks = 14f;
    public const float RatSpawnMaxRadiusBlocks = 36f;
    public const int RatSpawnTries = 8;
    public const int RatSpawnSearchHalfHeight = 10;
    public const int RatSpawnScanDepth = 16;
    public const int RatSpawnMaxSkyLight = 3;
    public const float RatPackSpreadBlocks = 3f;
    public const int RatPackMin = 2;
    public const int RatPackMax = 4;
    public const int PlagueRatMinTier = 1;
    public const float PlagueRatChance = 0.25f;

    // --- Skittish critters (SkittishCritter: the mouse, the lizard, the grasshopper, the jerboa) ---
    // Each strolls until somebody a hit could hurt is within its range, then bolts away from them (veering up to
    // SkittishVeerDegrees either way) at its dart factor for SkittishFleeSeconds, and again while they keep near.
    // A tuning is: height, half width, walk speed, dart factor, range, jump speed, hop speed. The mouse and the
    // lizard are no insects: they are the size of a small mob, too big to squash.
    // A hopper (a hop speed above 0: the grasshopper, the jerboa) never walks: it stands still on the ground and
    // moves only in leaps, each a take-off at its hop speed up (its jump speed after a leap a step stopped) and its
    // walk or dart speed along, with SkittishHopRestMin..MaxSeconds on the ground between two leaps of a stroll and
    // SkittishHopFleeRestSeconds between two of a flight. Its walk clip is the leap, played once per hop.
    public const float SkittishFleeSeconds = 1.5f;
    public const float SkittishVeerDegrees = 35f;
    public const float SkittishHopRestMinSeconds = 0.6f;
    public const float SkittishHopRestMaxSeconds = 2.2f;
    public const float SkittishHopFleeRestSeconds = 0.08f;
    public const float SkittishHopBlockedFraction = 0.3f;
    public static readonly SkittishTuning MouseTuning = new(0.28f, 0.2f, 1.8f, 3f, 5f, MobConfig.StepJumpSpeed);
    public static readonly SkittishTuning LizardTuning = new(0.2f, 0.2f, 1.6f, 3.4f, 5f, MobConfig.StepJumpSpeed);
    public static readonly SkittishTuning GrasshopperTuning = new(0.1f, 0.07f, 1.6f, 2.6f, 2.5f, MobConfig.StepJumpSpeed, 5f);
    public static readonly SkittishTuning JerboaTuning = new(0.18f, 0.09f, 1.8f, 2.8f, 5f, MobConfig.StepJumpSpeed, 4.5f);
    public const float MouseSpawnWeight = 3f;
    public const float LizardSpawnWeight = 3f;
    public const float GrasshopperSpawnWeight = 4f;
    public const float JerboaSpawnWeight = 3f;
    public const int SkittishGroupMin = 1;
    public const int SkittishGroupMax = 3;

    // --- Shell critters (ShellCritter: the snail, the crystal snail, the hermit crab, the skull crab) ---
    // Each strolls until somebody a hit could hurt is within ShellWithdrawRangeBlocks, then holds its hide pose
    // until ShellHideSeconds after the last moment anybody was that near. The snails keep to damp ground (the
    // waterside, the whole jungle) and the crystal caves, the hermit crab to the beaches, the skull crab to hell's
    // ashlands.
    public const float ShellWithdrawRangeBlocks = 3f;
    public const float ShellHideSeconds = 2.5f;
    public const float SnailSpawnWeight = 2f;
    public const float CrystalSnailSpawnWeight = 4f;
    public const float HermitCrabSpawnWeight = 4f;
    public const float SkullCrabSpawnWeight = 3f;
    public const int ShellGroupMin = 1;
    public const int ShellGroupMax = 3;
    public const float SnailHeight = 0.14f;
    public const float SnailHalfExtent = 0.09f;
    public const float SnailWalkSpeed = 0.14f;
    // The hermit crab and the skull crab: about the mouse's size, so no step squashes them
    public const float ShellCrabHeight = 0.36f;
    public const float ShellCrabHalfExtent = 0.2f;
    public const float ShellCrabWalkSpeed = 0.8f;

    // A hurt skull crab comes out after whoever did it for SkullCrabAngerSeconds, at SkullCrabChaseSpeedFactor times
    // its walk, and pinches whoever is within SkullCrabPinchReach for SkullCrabPinchDamage and SkullCrabPoisonScale
    // of the poison effect's time, at most every SkullCrabPinchCooldownSeconds.
    public const float SkullCrabAngerSeconds = 8f;
    public const float SkullCrabChaseSpeedFactor = 3f;
    public const float SkullCrabPinchReach = 0.9f;
    public const int SkullCrabPinchDamage = 1;
    public const float SkullCrabPinchCooldownSeconds = 1.3f;
    public const float SkullCrabPoisonScale = 0.4f;

    // --- Moths (Moth: the moth, the ember moth, the frost moth, the ash moth) ---
    // One rig and body. The moth flies the surface nights and the ember moth the Charred ones, the frost moth the
    // frozen caves and the ash moth hell's ashlands, at any hour. All but the ash moth are drawn to light.
    public const float MothSpawnWeight = 4f;
    public const float EmberMothSpawnWeight = 5f;
    public const float FrostMothSpawnWeight = 5f;
    public const float AshMothSpawnWeight = 5f;
    public const int MothGroupMin = 2;
    public const int MothGroupMax = 4;
    public const int AshMothGroupMin = 4;
    public const int AshMothGroupMax = 8;
    public const float MothHeight = 0.1f;
    public const float MothHalfExtent = 0.13f;
    public const float MothCruiseSpeed = 2f;
    public const float MothVerticalSpeed = 1.5f;
    public const float MothAcceleration = 6f;
    public const float MothHoverMinBlocks = 0.6f;
    public const float MothHoverMaxBlocks = 3f;
    public const float MothMinClearanceBlocks = 0.3f;
    public const float MothBobBlocks = 0.35f;
    public const float MothBobHz = 2.6f;
    public const float AshMothCruiseSpeed = 0.9f;
    public const float AshMothVerticalSpeed = 0.7f;
    public const float AshMothBobBlocks = 0.2f;
    public const float AshMothBobHz = 1.1f;

    // --- The light lure (LightLure) ---
    // A light-drawn flyer looks every LightLureScanSeconds for the nearest block emitting LightLureMinEmission or
    // more within LightLureRangeBlocks (LightLureRangeUpBlocks up or down) that nothing solid hides, and circles it
    // LightLureOrbitMin..MaxBlocks out at LightLureOrbitRadiansPerSecond, LightLureOrbitLiftBlocks over its center
    // and bobbing LightLureOrbitBobBlocks.
    public const float LightLureScanSeconds = 2.5f;
    public const float LightLureRangeBlocks = 8f;
    public const float LightLureRangeUpBlocks = 4f;
    public const int LightLureMinEmission = 8;
    public const float LightLureOrbitMinBlocks = 0.7f;
    public const float LightLureOrbitMaxBlocks = 1.5f;
    public const float LightLureOrbitRadiansPerSecond = 1.6f;
    public const float LightLureOrbitLiftBlocks = 0.4f;
    public const float LightLureOrbitBobBlocks = 0.3f;
}
