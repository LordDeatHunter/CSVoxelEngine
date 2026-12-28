using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Game-feel effect tuning: landing and footstep dust, slime splats, hit sparks, the death poof,
/// blast shake and push, falling-block dust, lava steam, the tree thud, the tower collapse, water
/// splashes, tool shatter, the pickup sparkle, the low-health vignette, the damage arc and the
/// surfacing droplets.
/// </summary>
public static class JuiceConfig
{
    // --- Landing dust (LandingDust rules, GroundDust spawner, drawn as BlockDebris chips) ---
    // A body landing from a real fall kicks up chips of the block it landed on: none below the
    // minimum fall, then more and faster ones the longer the drop (MathUtils.ImpactStrength),
    // reaching the caps at the full fall. Cosmetic: never on a headless server.
    public const float LandingDustMinFallBlocks = 3f;
    public const float LandingDustFullFallBlocks = 14f;
    public const int LandingDustMinCount = 4;
    public const int LandingDustMaxCount = 18;
    // Blocks per second the chips fly out at, mostly sideways so the burst spreads along the ground
    public const float LandingDustMinSpeed = 1.6f;
    public const float LandingDustMaxSpeed = 4.5f;
    // Edge length of a dust chip, smaller than a mining chip so it reads as grit
    public const float LandingDustSize = 0.08f;

    // --- Slime splat (LandingDust.Splat*, GroundDust): a landing slime throws chips of its own
    // green instead of the ground's dust. Every hop's landing splats, growing with the impact like
    // its squash kick: nothing under the minimum (a bob in water, the hair a resting body settles),
    // full at the kick's own clamp (Slime's 20 blocks/s). ---
    public const float SlimeSplatMinImpact = 3f;
    public const float SlimeSplatFullImpact = 20f;
    public const int SlimeSplatMinCount = 3;
    public const int SlimeSplatMaxCount = 10;
    // Blocks per second the goo flies out at
    public const float SlimeSplatMinLaunch = 1.2f;
    public const float SlimeSplatMaxLaunch = 3.2f;
    public const float SlimeSplatSize = 0.1f;
    // sRGB color of the goo when the slime's model has no skin to read its green from
    public static readonly Vector3 SlimeSplatFallbackColor = new(0.45f, 0.78f, 0.35f);

    // --- Mob hit sparks (BlockDebrisSystem.Spark): a punch, slice or thrown hit that connects
    // throws a few pale chips off the mob's body where the striker faces it. Cosmetic:
    // singleplayer and a client (its predicted connect), never a server. ---
    public const int HitSparkCount = 6;
    // Blocks per second the sparks fly out at
    public const float HitSparkSpeed = 2.8f;
    public const float HitSparkSize = 0.07f;

    // --- The chips a tool that bites a mob harder (its entity file's toolDamage) knocks off it, in the mob's blood color:
    // more, faster and bigger than the sparks ---
    public const int ToolChipCount = 16;
    public const float ToolChipSpeed = 3.8f;
    public const float ToolChipSize = 0.13f;
    public static readonly Vector3 HitSparkColor = new(1f, 0.96f, 0.8f);
    // A held spell a mob shrugs off (fire on a hell mob) hits many times a second: it rings off it once in this long
    public const double HeldGlanceGapSeconds = 0.4;

    // --- Gore (BlockDebrisSystem.Gore): a connecting hit spurts droplets of the mob's blood color
    // (EntityType.BloodColor, its entity file's `blood`) out the far side of the blow; a killing blow sprays more ---
    public const int GoreHitCount = 7;
    public const int GoreKillCount = 16;
    // Detached rig pieces use fixed seconds per sweep and speeds in blocks per second.
    public const float BoneStep = 1f / 120f;
    public const float BoneTurnSeconds = 0.35f;
    public const float BoneMinImpact = 1.5f;
    public const float BoneLift = 2.9f;
    public const float BoneSpeed = 1.65f;
    public const float BoneRestitution = 0.2f;
    public const float SlimeMeltAt = 0.28f;
    public const float SlimePoolSpeed = 0.42f;
    public const float SlimePoolDropSize = 0.26f;
    public const float SplatSpread = 3.4f;
    public const float GoreSpeed = 2.6f;
    public const float GoreSize = 0.06f;
    // A dead mob's blood stays: the droplets of the killing blow, and a spill out of the body as its corpse goes
    // (GroundDust.DeathPoof, GoreSpillCount droplets at GoreSpillSpeed, a little bigger), lie where they land as
    // stains for GoreLingerSeconds past the corpse (each up to GoreLingerJitter of that sooner) before they fade
    public const float GoreLingerSeconds = 7f;
    public const float GoreLingerJitter = 0.35f;
    public const int GoreSpillCount = 12;
    public const float GoreSpillSpeed = 2.3f;
    public const float GoreSpillSizeScale = 1.4f;
    // A small body bleeds less (GoreAmount): the counts above, and the death burst's chips, are those of a body
    // GoreFullBodyHeight tall or taller; a shorter one sheds its share of them (never under GoreMinScale, and always
    // one), each droplet smaller by the square root of that share
    public const float GoreFullBodyHeight = 0.6f;
    public const float GoreMinScale = 0.1f;

    // --- Mob death poof (GroundDust.DeathPoof): a mob whose death animation just ended bursts
    // into chips of its own skin color (LandingDust.SkinColor of its model), so a goblin throws
    // goblin-colored chips and a slime its green. Cosmetic: singleplayer and a client, never a server. ---
    public const int MobDeathPoofCount = 12;
    // Blocks per second the chips fly out at, between a landing splat and a mining burst
    public const float MobDeathPoofSpeed = 2.4f;
    public const float MobDeathPoofSize = 0.1f;
    // sRGB color of the chips when the mob's model has no skin to read one from
    public static readonly Vector3 MobDeathPoofFallbackColor = new(0.62f, 0.5f, 0.42f);
    // A gray textureless block tile (its mean gray is BiomeTintTextureGray) that a plain-color chip
    // wears on every face, so BiomeTint.VertexTint lands the chip on its target color
    public const string ColorChipTile = "grass_top_textureless";

    // --- Placement dust (BlockPlacer): a placed solid block puffs a few of its own chips off the
    // face it was pressed against ---
    public const int PlaceDustCount = 6;
    public const float PlaceDustSpeed = 1.2f;
    public const float PlaceDustSize = 0.07f;

    // --- Sprint footstep dust (FootstepDust rules, GroundDust): while sprinting on foot over loose
    // ground (a block with "footstepDust"), every footfall of the gait kicks up a tiny puff ---
    public const int FootstepDustCount = 5;
    // Blocks per second the grit flies out at, well under a landing's
    public const float FootstepDustSpeed = 1.3f;
    // On top of that a footfall kicks its grit up and back, against the run (blocks per second)
    public const float FootstepDustLift = 2.2f;
    public const float FootstepDustKickBack = 1.5f;
    public const float FootstepDustSize = 0.085f;
    // Horizontal blocks per second the body must really be covering: a sprint held against a wall
    // never puffs
    public const float FootstepDustMinSpeed = 4f;

    // --- TNT blast shake (ShakeFalloff): a blast shakes the local camera with this much trauma
    // inside TntManager.BlastRadius, falling off as radius / distance and gone at the range.
    // Cosmetic: singleplayer and a client, never a headless server. ---
    public const float BlastShakeStrength = 1f;
    public const float BlastShakeRangeBlocks = 48f;
    // A client sees a blast as a primed-TNT mirror leaving the server's snapshot with at most this
    // much of its locally burnt-down fuse left (the server only drops a cube when it detonates)
    public const float BlastMirrorFuseSlackSeconds = 0.5f;

    // --- TNT blast push (BlastImpulse): a blast shoves every loose thing within TntManager.BlastRadius
    // away from its center, this many blocks per second at the center, falling linearly to nothing at
    // the radius. The direction is tipped up by the bias so things are tossed, not skated. Gameplay:
    // singleplayer and the server (a player's share goes through its queued knockback). ---
    public const float BlastPushMaxSpeed = 14f;
    public const float BlastPushUpBias = 0.5f;

    // --- Falling block landing dust (LandingDust.FallingBlock*, GroundDust.LandBlock): a sand or gravel
    // cube that settles throws chips of itself out from under its rim, more and faster the longer it
    // fell, none under the minimum (a lip slide) and none under water. A client, which never sees the
    // fall, puffs as if the cube fell the client fall. Cosmetic: never on a headless server. ---
    public const float FallingBlockDustMinFallBlocks = 0.75f;
    public const float FallingBlockDustFullFallBlocks = 10f;
    public const int FallingBlockDustMinCount = 6;
    public const int FallingBlockDustMaxCount = 20;
    public const float FallingBlockDustMinSpeed = 1.6f;
    public const float FallingBlockDustMaxSpeed = 4.4f;
    public const float FallingBlockDustSize = 0.1f;
    public const float FallingBlockDustClientFallBlocks = 3f;

    // --- Steam on lava hardening (FluidManager.HardenedCells -> FireParticleSystem.Puff of
    // FireParticleKind.Steam on the campfire instance): a cell contact hardening turns solid puffs
    // this many pale steam particles off its top, scattered across the spread; at most the cap of
    // cells (within FireParticleRadius of the camera) puff in one frame, so a lake meeting the sea
    // never floods the particle ring. ---
    public const int SteamPuffSmoke = 8;
    public const float SteamPuffSpread = 0.9f;
    public const int SteamPuffMaxCellsPerFrame = 12;
    // A mob water hurts (a magmaborn in a stream, WaterScaldEffects) sheds this much steam a second and hisses this often
    public const float ScaldSteamPerSecond = 14f;
    public const float ScaldHissSeconds = 2.2f;
    // Hot metal thrown into water (HotMetalQuenchEffects): the burst (steam, sparks and droplets, across the spread), then
    // steam and spitting droplets that thin out over the boil
    public const int QuenchSteamPuffs = 14;
    public const int QuenchSparks = 7;
    public const int QuenchDroplets = 12;
    public const float QuenchSpread = 0.6f;
    public const float QuenchBoilSeconds = 2f;
    public const float QuenchSteamPerSecond = 26f;
    public const float QuenchSpitsPerSecond = 12f;
    public const float QuenchSpitSpeed = 2.6f;
    public const float SteamLifetime = 2.2f;
    public const float SteamRise = 1.1f;
    public const float SteamSize = 0.3f;
    public const float SteamGrow = 0.35f;
    public const float SteamAlpha = 0.6f;

    // --- Air jump poof (AmbientEffects.AirJumpPoof, FireParticleKind.Cloud on the campfire instance): the cloud
    // boots' air jump bursts a flat ring of white puffs out from the jumper's feet, flung fast and braked hard by
    // the drag so the ring stops about a block and a half out, each puff shrinking away over its life ---
    public const int AirJumpPoofCount = 40;
    public const float AirJumpPoofSpread = 0.3f;
    public const float AirJumpPoofLifetime = 0.5f;
    public const float AirJumpPoofMinSpeed = 6f;
    public const float AirJumpPoofMaxSpeed = 10f;
    /// <summary>How quickly a puff's speed dies off, per second (exponential: the speed falls by e every 1/drag
    /// seconds).</summary>
    public const float AirJumpPoofDrag = 7f;
    /// <summary>Vertical speed as a share of the outward speed, either way: a little lift, so the ring is not a sheet.</summary>
    public const float AirJumpPoofLift = 0.08f;
    public const float AirJumpPoofSize = 0.4f;
    public const float AirJumpPoofAlpha = 0.85f;

    // --- Tree fall thud (TopplingTree.TryTakeLanding -> BlockEditor.ThudTree): the moment a felled tree
    // swings flat it shakes the local camera (ShakeFalloff: this strength, scaled by how much of
    // TreeThudFullWoodCells of wood fell, full within the near radius, gone at the range), bursts
    // leaves off its landed canopy and kicks the ground's dust up under the trunk at a few points.
    // Cosmetic: singleplayer only (a client sees no toppling tree), never a server. ---
    public const float TreeThudShakeStrength = 0.6f;
    public const int TreeThudFullWoodCells = 12;
    public const float TreeThudShakeNearBlocks = 6f;
    public const float TreeThudShakeRangeBlocks = 36f;
    public const int TreeThudDustPoints = 8;
    public const int TreeThudDustCount = 5;
    public const float TreeThudDustSpeed = 2.6f;

    // --- Skeleton King's slam (GroundHeave, AmbientEffects.UpdateBossEffects): where the club strikes, the full-cube
    // ground within SlamHeaveRadiusBlocks pops up and settles back over SlamHeaveSeconds per block, the ring rippling out
    // at SlamHeaveWaveSpeed, each block rising SlamHeaveHeight near the strike and EdgeShare of it at the rim; a copy is
    // drawn raised (never a cell write) while it stands at least SlamHeaveMinDrawLift up, and the camera jolts by its
    // distance (ShakeFalloff). Only slams within SlamHeaveEffectRangeBlocks of the eye heave. Cosmetic: singleplayer and
    // a client (from its mirror's own clip), never a server. ---
    public const float SlamHeaveRadiusBlocks = 6f;
    public const int SlamHeaveSearchDepth = 3;
    public const float SlamHeaveHeight = 0.7f;
    public const float SlamHeaveEdgeShare = 0.35f;
    public const float SlamHeaveSeconds = 0.32f;
    public const float SlamHeaveWaveSpeed = 11f;
    public const float SlamHeaveMinDrawLift = 0.02f;
    public const float SlamHeaveEffectRangeBlocks = 80f;
    public const float SlamShakeStrength = 0.55f;
    public const float SlamShakeNearBlocks = 6f;
    public const float SlamShakeRangeBlocks = 40f;

    // --- The Skeleton King's wind-up telegraphs and block rise (GroundHeave.Tremble / Spike, AmbientEffects.KingHazardLooks):
    // while an attack winds up, the ground columns it will hit shiver at TelegraphTrembleHertz, from TelegraphTrembleStartShare
    // of TelegraphTrembleHeight to all of it as the blow nears, under the attack's ground marks (below); every block rise
    // burst throws its column RiseSpikeHeight up over RiseSpikeSeconds. ---
    public const float TelegraphTrembleHeight = 0.14f;
    public const float TelegraphTrembleHertz = 9f;
    public const float TelegraphTrembleStartShare = 0.25f;
    public const float RiseSpikeHeight = 1.15f;
    public const float RiseSpikeSeconds = 0.55f;

    /// <summary>sRGB of the ground mark under a winding-up blow (GroundMark, KingGroundMarks).</summary>
    public static readonly System.Numerics.Vector3 TelegraphBlowColor = new(0.9f, 0.16f, 0.1f);

    /// <summary>sRGB of the ground marks on the spots a summon will raise its dead on.</summary>
    public static readonly System.Numerics.Vector3 TelegraphSummonColor = new(0.45f, 0.95f, 0.55f);

    /// <summary>sRGB of the sandworm's quicksand, where a glob is coming down and where the pool lies: wet sand.</summary>
    public static readonly System.Numerics.Vector3 QuicksandColor = new(0.36f, 0.24f, 0.1f);

    /// <summary>sRGB of the sandworm's venom, where it is coming down and where a pool of it lies: bile.</summary>
    public static readonly System.Numerics.Vector3 VenomColor = new(0.42f, 0.55f, 0.16f);

    // --- Ground marks (GroundMarkRenderer, ground-mark-fragment.glsl): a boss's telegraph is a translucent decal on the
    // ground it will strike: a faint Wash over all of it, a Fill growing from its origin as the wind-up runs out, and a
    // Rim RimWidth (a share of the mark's span) wide round its outside, each an alpha; faded out from FadeNear to FadeFar. ---
    public const float GroundMarkWash = 0.225f;
    public const float GroundMarkFill = 0.26f;
    public const float GroundMarkRim = 0.5f;
    public const float GroundMarkRimWidth = 0.05f;
    public const float GroundMarkFadeNear = 48f;
    public const float GroundMarkFadeFar = 80f;
    /// <summary>The disc a summon spot, a rain spot or a cage spot is marked with.</summary>
    public const float GroundMarkSpotRadius = 0.9f;

    // --- The Skeleton King's eruption and ward looks (AmbientEffects.KingHazardLooks) ---
    /// <summary>Trauma of one eruption burst at the near distance.</summary>
    public const float EruptionShakeStrength = 0.15f;

    /// <summary>Chips a second a warded king sheds.</summary>
    public const float KingChipsPerSecond = 24f;

    // --- Tower collapse (TowerCollapseEffects, CollapseDebris): while a defeated battle tower falls into
    // its ruin, every unbreakable cell the collapse rewrites within the effect range crumbles into a few
    // chips of itself (at most ChipsPerSecond of them in all), the cells near the wall (from
    // MinRadiusShare of the footprint radius out) that fall away to air with the cell outside them open,
    // so the block clears the wall, throw whole blocks off the tower
    // (at most LaunchesPerSecond, never more than DebrisMax alive), and the camera rumbles by its distance
    // to the nearest falling cell (ShakeFalloff), a pulse every RumblePulseSeconds like the sandworm's
    // thump, until RumbleHoldSeconds after the last one. A thrown block tumbles through the air, bounces and rolls
    // along the ground (it only reads the terrain: no cell, body, damage or save ever sees it) and at the
    // end of its life bursts into BurstChips chips, jolting a camera close by. Cosmetic: singleplayer and
    // a client (from the cells its journal brings), never a server. ---
    public const float TowerCollapseEffectRangeBlocks = 96f;
    public const int TowerCollapseChipsPerCell = 2;
    public const float TowerCollapseChipsPerSecond = 100f;
    // Blocks per second a crumbling cell's chips fly out at, and their edge length (coarser than a
    // mining chip, so the rubble reads from across the tower)
    public const float TowerCollapseChipSpeed = 3f;
    public const float TowerCollapseChipSize = 0.2f;
    public const float TowerCollapseRumbleStrength = 0.5f;
    public const float TowerCollapseRumbleNearBlocks = 16f;
    public const float TowerCollapseRumbleRangeBlocks = 64f;
    public const float TowerCollapseRumblePulseSeconds = 0.3f;
    public const float TowerCollapseRumbleHoldSeconds = 0.6f;
    public const float TowerDebrisMinRadiusShare = 0.75f;
    public const float TowerDebrisLaunchesPerSecond = 60f;
    public const int TowerDebrisMax = 288;
    // Blocks per second a thrown block leaves the tower at: away from its center, upward and sideways
    public const float TowerDebrisOutwardSpeedMin = 2.5f;
    public const float TowerDebrisOutwardSpeedMax = 6f;
    public const float TowerDebrisLiftMax = 4f;
    public const float TowerDebrisSideSpeed = 1.5f;
    // Edge length of a thrown block, in blocks
    public const float TowerDebrisSizeMin = 0.55f;
    public const float TowerDebrisSizeMax = 0.9f;
    // Seconds a thrown block lives before it bursts: one thrown off the top falls for about two
    // seconds, so it still lands, rolls and lies a moment at the foot of the wall
    public const float TowerDebrisLifetimeMin = 4f;
    public const float TowerDebrisLifetimeMax = 6f;
    // Radians per second a thrown block tumbles at in the air
    public const float TowerDebrisTumbleMin = 2f;
    public const float TowerDebrisTumbleMax = 8f;
    // How fast the ground scrubs a rolling block's speed, per second (gentler than BodyMotion.GroundFriction)
    public const float TowerDebrisRollFriction = 1.6f;
    // The chips a thrown block bursts into, and how fast they fly
    public const int TowerDebrisBurstChips = 14;
    public const float TowerDebrisBurstSpeed = 4f;
    public const float TowerDebrisBurstShake = 0.15f;
    public const float TowerDebrisBurstShakeNearBlocks = 3f;
    public const float TowerDebrisBurstShakeRangeBlocks = 20f;
    // --- The garden bosses' show (GardenBossEffects, GardenGroundMarks). Standing thorns are marked in GardenThornColor, every
    // blow in the blow color. Dust falls from the ceiling over a boulder's disc and chips fly off a wave's crest every
    // GardenDustSeconds; a wave is the floor's own blocks rising GardenWaveHeight at its crest and settling
    // GardenWaveHalfWidth to either side (GroundWave), from ground that trembled GardenWaveTrembleRadius round its start;
    // the camera rumbles every GardenRumbleSeconds while the Old Bloom gets over a heart; leaves (GardenLeafColor) and heart
    // sap (GardenHeartColor) fly off the bodies, pollen (GardenPollenColor) out of the Old Bloom as its spores burst out. The enraged Antlered
    // One is mixed toward GardenRageColor by GardenRageTint. Each shake is the trauma within GardenShakeNearBlocks, fading
    // out to GardenShakeRangeBlocks. Cosmetic: singleplayer and a client, never a server. ---
    public static readonly System.Numerics.Vector3 GardenThornColor = new(0.72f, 0.25f, 0.85f);
    public static readonly System.Numerics.Vector3 GardenLeafColor = new(0.45f, 0.72f, 0.22f);
    public static readonly System.Numerics.Vector3 GardenPollenColor = new(0.93f, 0.7f, 0.28f);
    public static readonly System.Numerics.Vector3 GardenHeartColor = new(1f, 0.42f, 0.35f);
    public static readonly System.Numerics.Vector3 GardenRageColor = new(1f, 0.45f, 0.15f);
    public const float GardenRageTint = 0.16f;
    public const float GardenDustSeconds = 0.07f;
    public const float GardenDustSize = 0.09f;
    public const float GardenChipSize = 0.13f;
    public const int GardenCrestChips = 12;
    public const float GardenWaveHeight = 0.9f;
    public const float GardenWaveHalfWidth = 1.2f;
    public const float GardenWaveTrembleRadius = 3.2f;
    public const float GardenRumbleSeconds = 0.22f;
    public const float GardenRumbleShake = 0.13f;
    public const float GardenShakeNearBlocks = 9f;
    public const float GardenShakeRangeBlocks = 40f;
    public const float GardenRootShake = 0.08f;
    public const float GardenSwingShake = 0.16f;
    public const float GardenBoulderShake = 0.2f;
    public const float GardenSlamShake = 0.5f;
    public const float GardenRoarShake = 0.4f;
    public const float GardenLandShake = 0.65f;
    // A leaf of the covered Old Bloom that shrugged off a blow (BloomLeaves): it swings GardenLeafWobbleCycles times about
    // its base, knocked in by up to GardenLeafWobbleRadians, its tip that share of it more and a little late
    public const float GardenLeafWobbleSeconds = 0.9f;
    public const float GardenLeafWobbleCycles = 3.5f;
    public const float GardenLeafWobbleRadians = 0.17f;
    public const float GardenLeafTipFactor = 0.8f;
    public const float GardenLeafTipLagSeconds = 0.06f;
    // Where its shreds fly from: so far out from the stalk and up from the floor, in blocks
    public const float GardenLeafOut = 2.2f;
    public const float GardenLeafUp = 2.2f;

    // --- The pharaoh's show (PharaohEffects, PharaohGroundMarks): the sun's marks and beams are gold, the sand's marks sandy,
    // the crook's line curse green and scarabs burst into their shells' color. Particles go up every PharaohStepSeconds while
    // the eye is within PharaohShowRangeBlocks; the storm throws up to PharaohStormStreaks of sand a step out to
    // PharaohStormWidth past its eye. A beam stands PharaohBeamHeight over the floor, PharaohBeamWidth as wide as a staff's;
    // the sun shows PharaohSunRays rays and is heard to charge its last PharaohSunChargeSeconds. Shakes fall off like the garden
    // bosses' above. Cosmetic: singleplayer and a client, never a server. ---
    public static readonly System.Numerics.Vector3 PharaohSunColor = new(1f, 0.74f, 0.2f);
    public static readonly System.Numerics.Vector3 PharaohSandMarkColor = new(0.86f, 0.62f, 0.3f);
    public static readonly System.Numerics.Vector3 PharaohCurseColor = new(0.35f, 0.85f, 0.4f);
    public static readonly System.Numerics.Vector3 PharaohShellColor = new(0.16f, 0.32f, 0.55f);
    public const float PharaohStepSeconds = 0.03f;
    public const float PharaohShowRangeBlocks = 60f;
    public const int PharaohStormStreaks = 21;
    public const float PharaohStormWidth = 11f;
    public const float PharaohBeamHeight = 0.5f;
    public const float PharaohBeamWidth = 2.1f;
    public const int PharaohSunRays = 12;
    public const float PharaohSunChargeSeconds = 2.4f;
    public const float PharaohCutShake = 0.1f;
    public const float PharaohBlowShake = 0.26f;
    public const float PharaohFlareShake = 0.5f;
    public const float PharaohStormShake = 0.05f;

    // --- The forest ents' show (EntEffects), with the garden bosses' chips and shakes above: one asleep creaks every
    // EntCreakMinSeconds to EntCreakMaxSeconds while somebody is within EntCreakRangeBlocks, and a leaf falls over each
    // acorn's mark every EntLeafSeconds; each block its waking crown sheds flies apart in EntShedChips. Cosmetic:
    // singleplayer and a client, never a server. ---
    public const float EntCreakMinSeconds = 9f;
    public const float EntCreakMaxSeconds = 18f;
    public const float EntCreakRangeBlocks = 12f;
    public const float EntLeafSeconds = 0.09f;
    public const int EntShedChips = 3;
    public const float EntShedChipSize = 0.17f;

    // --- The Magma Elemental's show (VolcanoBossEffects, MagmaGroundMarks). Its telegraphs are ground marks in the
    // blow color (TelegraphBlowColor); the ring where it will surface is MagmaSurfacingColor, dark against the lava.
    // Its body is tinted (MagmaElemental.BodyTint): toward MagmaHotColor as a wind-up runs (up to MagmaWindupTint),
    // pulsing with it while shielded (MagmaShieldTint), toward MagmaCrustColor while spent (MagmaSpentTint). Where a
    // mark strikes, molten sparks (MagmaSparkColor) fly and the camera jolts by its distance (ShakeFalloff, within
    // MagmaShakeNearBlocks at full strength, out to MagmaShakeRangeBlocks), each kind by its own strength; gliding
    // under the lava it throws MagmaWakeSparks sparks every MagmaWakeSeconds. Each boulder (VolcanoRockfall) bursts, where its
    // mark struck, into BoulderBurstChips chips of itself and jolts a camera close by. Cosmetic: singleplayer and a
    // client (from its mirror's own clips and the marks and boulders it mirrors), never a server. ---
    public static readonly System.Numerics.Vector3 MagmaSparkColor = new(1f, 0.45f, 0.1f);
    public static readonly System.Numerics.Vector3 MagmaHotColor = new(1f, 0.78f, 0.28f);
    public static readonly System.Numerics.Vector3 MagmaCrustColor = new(0.1f, 0.07f, 0.07f);
    public const float MagmaWindupTint = 0.45f;
    public const float MagmaShieldTint = 0.4f;
    public const float MagmaSpentTint = 0.6f;
    public const float MagmaShakeNearBlocks = 10f;
    public const float MagmaShakeRangeBlocks = 48f;
    public const float MagmaSlamShake = 0.3f;
    public const float MagmaCrushShake = 0.42f;
    public const float MagmaSmashShake = 0.55f;
    public const float MagmaSweepShake = 0.15f;
    public const float MagmaSurgeShake = 0.12f;
    public const float MagmaEruptShake = 0.22f;
    public const float MagmaBombShake = 0.15f;
    public const float MagmaSurfaceShake = 0.22f;
    public const float MagmaRoarShake = 0.5f;
    // Dying it melts (the death clip's melt events): each throws MagmaMeltGouts thick, slow gouts and a ring
    // MagmaMeltRing as strong as a roar's with a low rumble (MagmaDeathShake), and a heavy drop falls off the sagging
    // body every MagmaMeltDripSeconds.
    public const float MagmaDeathShake = 0.2f;
    public const int MagmaMeltGouts = 7;
    public const float MagmaMeltGoutSpeed = 4f;
    public const float MagmaMeltGoutSize = 0.26f;
    public const float MagmaMeltRing = 0.8f;
    public const float MagmaMeltDripSeconds = 0.14f;
    public const float MagmaWakeSeconds = 0.07f;
    public const int MagmaWakeSparks = 3;
    // Its lava (VolcanoBossEffects into LavaStirSystem; the lava shader does the rest). Each line is one disturbance:
    // radius, heave (blocks), heat (0..1), then drag or swirl (blocks of texture drag). Gliding it pushes a mound with
    // the lava dragged along, and every MagmaStirWakeGapSeconds leaves a patch that widens by MagmaStirWakeSpread and
    // settles over MagmaStirWakeSeconds. Asleep the lava turns slowly over it; waiting under its surfacing ring the spot
    // swells and heats as the ring fills; up, the lava turns in a band
    // MagmaStirWaistWidth either side of a line that far out from its foot, faster as a wind-up runs. Rising throws
    // a bulge and then a ring out to MagmaStirBurstRadius over MagmaStirBurstSeconds (a roar and each melt of its death throw
    // one too); sinking pulls the surface down and a ring closes in over it.
    public const float MagmaStirRadius = 4.2f;
    public const float MagmaStirGlideHeave = 0.11f;
    public const float MagmaStirGlideHeat = 1f;
    public const float MagmaStirGlideDrag = 1.1f;
    public const float MagmaStirWakeGapSeconds = 0.22f;
    public const float MagmaStirWakeSeconds = 3.6f;
    public const float MagmaStirWakeSpread = 2.6f;
    public const float MagmaStirWakeRadius = 2.6f;
    public const float MagmaStirWakeHeat = 0.85f;
    public const float MagmaStirWakeDrag = 0.6f;
    public const float MagmaStirSleepSwirl = 0.35f;
    public const float MagmaStirSleepHeat = 0.5f;
    public const float MagmaStirWaitHeat = 1f;
    public const float MagmaStirWaitHeave = 0.1f;
    public const float MagmaStirWaistSwirl = 0.45f;
    public const float MagmaStirSwingSwirl = 1.1f;
    public const float MagmaStirWaistHeat = 0.6f;
    public const float MagmaStirWaistWidth = 2.2f;
    public const float MagmaStirBulgeSeconds = 0.9f;
    public const float MagmaStirBurstRadius = 7.5f;
    public const float MagmaStirBurstSeconds = 2.6f;
    public const float MagmaStirBurstWidth = 1.6f;
    public const float MagmaStirBurstHeat = 1f;
    public const float MagmaStirSinkDip = 0.28f;
    public const float MagmaStirSinkSeconds = 1.6f;
    public static readonly System.Numerics.Vector3 MagmaSurfacingColor = new(0.5f, 0.03f, 0.02f);
    public const int BoulderBurstChips = 16;
    public const float BoulderBurstSpeed = 5f;
    public const float BoulderBurstChipSize = 0.22f;
    public const float BoulderBurstShake = 0.3f;
    public const float BoulderBurstShakeNearBlocks = 4f;
    public const float BoulderBurstShakeRangeBlocks = 24f;

    // --- Water splash (WaterSplash, WaterSplashTracker, BlockDebrisSystem.Splash): anything that
    // crosses a water surface throws pale droplets up from the water top, none under the minimum
    // speed, more and higher the faster it crossed (MathUtils.ImpactStrength), capped at the full
    // speed; the count scales with the body (1 for the player). A step farther than the teleport
    // distance splashes nothing, and a body still for the stale time counts as still. Cosmetic:
    // singleplayer and a client, never a headless server. ---
    public const float WaterSplashMinSpeed = 2.5f;
    public const float WaterSplashFullSpeed = 16f;
    public const int WaterSplashMinCount = 4;
    public const int WaterSplashMaxCount = 18;
    public const float WaterSplashMinLaunch = 1.8f;
    public const float WaterSplashMaxLaunch = 4.5f;
    public const float WaterSplashSize = 0.07f;
    public const float WaterSplashTeleportBlocks = 4f;
    public const float WaterSplashStaleSeconds = 0.3f;
    // How big a splash each kind of body throws, against the player's 1 (a mob's comes from its width)
    public const float WaterSplashSmallScale = 0.35f;
    public const float WaterSplashCubeScale = 1.4f;
    // sRGB color of a droplet: a pale water-blue
    public static readonly Vector3 WaterSplashColor = new(0.72f, 0.86f, 1f);

    // --- Tool break shatter (ToolShatter): a tool whose durability runs out bursts into chips of
    // its sprite's mean color at the hand, and its hotbar slot flashes. Cosmetic: never a server. ---
    public const int ToolShatterCount = 10;
    // Blocks per second the chips fly out at
    public const float ToolShatterSpeed = 3f;
    public const float ToolShatterSize = 0.08f;
    // sRGB color of the chips when the item's sprite cannot be read
    public static readonly Vector3 ToolShatterFallbackColor = new(0.75f, 0.7f, 0.6f);

    // --- Pickup sparkle (PickupSparkle, FireParticleKind.Glint): a few faint pixel stars in the item's
    // own color wink where a drop was collected, each growing dot -> plus -> hollow plus and going out.
    // Cosmetic: the server sends every pickup (PickupFxCodec), so other players' sparkle too. ---
    public const int PickupGlintCount = 4;
    // Width in blocks of the cube around the drop's last position the stars are scattered over
    public const float PickupGlintSpread = 0.45f;
    // Seconds each star waits after the one before it, plus up to half that again at random
    public const float PickupGlintStagger = 0.06f;
    public const float PickupGlintLifetime = 0.42f;
    // Side of one star's square, in blocks: its 7x7 texel grid, so a texel is about one 32-px block pixel
    public const float PickupGlintSize = 0.18f;
    // Blocks per second a star drifts up at
    public const float PickupGlintRise = 0.25f;
    // Peak opacity: faint, so the stars tint what is behind them rather than glitter
    public const float PickupGlintAlpha = 0.6f;
    // Share of its life a star spends as a dot, and (up to the second value) as a full plus; the rest is the
    // hollow plus, which fades out over the last PickupGlintFadeShare
    public const float PickupGlintDotUntil = 0.22f;
    public const float PickupGlintPlusUntil = 0.55f;
    public const float PickupGlintFadeShare = 0.35f;
    // The tint (PickupSparkle.Tint): a color's chroma is stretched by the boost, so coal's faint blue shows; its
    // brightest channel is then lifted toward the brightness, a fully gray color only to the gray share of it (the
    // stars are added light, so a bright gray would glint white), by at most the lift; then it is mixed the whiten
    // share toward white
    public const float PickupGlintSaturationBoost = 2f;
    public const float PickupGlintBrightness = 0.9f;
    public const float PickupGlintGrayBrightness = 0.5f;
    public const float PickupGlintMaxLift = 3f;
    public const float PickupGlintWhiten = 0.1f;
    // A drop this player took is collected at its own chest, under a first-person view: a pickup within the radius
    // of the eye (blocks) sparkles the lead (blocks) further along the level facing, where the drop was last seen
    public const float PickupGlintOwnRadius = 1.5f;
    public const float PickupGlintOwnLead = 0.6f;
    // sRGB color of the stars when the item has no readable sprite or tile
    public static readonly Vector3 PickupGlintFallbackColor = new(1f, 0.93f, 0.67f);

    // --- Conquered battle-tower floor (FloorConqueredEffects): when a floor's last skeleton falls and its door
    // opens, PulseCount shockwave shells, one every PulseIntervalSeconds, sweep out from the floor's axis across
    // its whole height at WaveSpeed blocks per second until they reach the wall (the floor's interior radius),
    // each lens bending the screen (post-fragment.glsl, Shockwave): a lens of half ShockwaveHalfThickness blocks
    // that pushes the picture ShockwavePushBlocks along the way out. The jingle plays when the camera is within
    // SoundRangeBlocks. Cosmetic: singleplayer and a client (from the door bit of the tower snapshot), never a
    // server. ---
    public const int FloorConqueredPulseCount = 3;
    public const float FloorConqueredPulseIntervalSeconds = 0.45f;
    public const float FloorConqueredWaveSpeed = 6f;
    public const float FloorConqueredShockwaveHalfThickness = 1.4f;
    public const float FloorConqueredShockwavePushBlocks = 1.2f;
    public const float FloorConqueredShockwaveRangeBlocks = 96f;
    public const float FloorConqueredSoundRangeBlocks = 48f;

    // --- Low-health vignette (LowHealthVignette, vignette-fragment.glsl) ---
    // Below the threshold (a fraction of the pool) the screen edge pulses red like a slow
    // heartbeat, its strength rising from the min to the max as health falls to nothing. Between
    // beats it eases down to the floor share of that strength rather than vanishing. Off while
    // dead and in creative.
    public const float LowHealthThreshold = 0.3f;
    public const float LowHealthPulseSeconds = 1.25f;
    public const float LowHealthMinStrength = 0.35f;
    public const float LowHealthMaxStrength = 0.85f;
    public const float LowHealthPulseFloor = 0.35f;
    // Damage direction arc (DamageDirection, vignette-fragment.glsl): a red arc on the screen edge
    // toward where the last mob blow came from, full for the hold and then faded out smoothly.
    public const float DamageArcHoldSeconds = 0.4f;
    public const float DamageArcFadeSeconds = 1.1f;
    // Surfacing droplets (SurfacingDroplets, vignette-fragment.glsl): when the eye comes up out of
    // water, drops streak down the screen, full for the hold and gone this long after surfacing.
    public const float SurfacingDropletHoldSeconds = 0.25f;
    public const float SurfacingDropletSeconds = 1.5f;
}
