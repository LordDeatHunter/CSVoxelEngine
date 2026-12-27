namespace VoxelEngine.Config;

/// <summary>
/// The sandworm boss's tuning (plans/SANDWORM.md): its chain of segments, the burrow, breach, air and dash
/// phases of its brain, and the contact it deals. Distances are blocks, speeds blocks per second, angles
/// degrees unless the name says radians.
/// </summary>
public static class SandwormConfig
{
    // --- The chain (SandwormChain) ---

    /// <summary>Segments in the chain: the head, the body rings and the tail.</summary>
    public const int SegmentCount = 14;

    /// <summary>Distance from the head to the first body segment.</summary>
    public const float HeadLinkBlocks = 2.75f;

    /// <summary>Distance between two body segments (the model's ring is this long plus an overlap).</summary>
    public const float BodyLinkBlocks = 2.5f;

    /// <summary>Distance from the last body segment to the tail.</summary>
    public const float TailLinkBlocks = 2.25f;

    /// <summary>The sharpest bend between two neighboring links; a tighter turn drags the rest along a wider arc.</summary>
    public const float MaxBendDegrees = 38f;

    /// <summary>Draw scale of the first body segment (the head is 1).</summary>
    public const float BodyScaleStart = 1f;

    /// <summary>Draw scale of the last body segment; the ones between taper linearly.</summary>
    public const float BodyScaleEnd = 0.7f;

    /// <summary>Draw scale of the tail.</summary>
    public const float TailScale = 0.6f;

    /// <summary>How fast a stretch of body hanging in the air falls to the sand once the head no longer carries it, in
    /// blocks per second, and how high its center rests there, as a share of its radius.</summary>
    public const float SettleSpeed = 14f;
    public const float RestShare = 0.35f;

    // --- Brain: the thump, the dig and its telegraph ---

    /// <summary>How long the summon's thumping lasts before the worm starts digging.</summary>
    public const float ThumpSeconds = 4f;

    /// <summary>How far under the sand surface the head travels while burrowed.</summary>
    public const float BurrowDepthBlocks = 5f;

    /// <summary>How far under the desert's surface a dragonfly wing still calls the worm: a dug pit, not a cave.</summary>
    public const float SummonDepthBlocks = 10f;

    /// <summary>Horizontal speed of the burrowed head at full health: faster than a sprint, so running only buys time
    /// while stamina lasts (CB-9).</summary>
    public const float DigSpeed = 12.5f;

    /// <summary>The burrowed head's speed at its most furious (no health left): the worm's speeds, turn, pauses and
    /// cooldowns all move from their calm value toward their furious one as its health falls (SandwormBrain.Aggression).</summary>
    public const float DigSpeedMax = 17f;

    /// <summary>The longest the dig leads a running target by: it digs toward where the target will be.</summary>
    public const float LeadMaxSeconds = 1.2f;

    /// <summary>How far ahead of a running target the locked breach point is set, in seconds of its run.</summary>
    public const float BreachLeadSeconds = 0.35f;

    /// <summary>How fast the head's height eases to its burrow (or slide) height.</summary>
    public const float VerticalEaseRate = 4f;

    /// <summary>Horizontal distance to its target at which the worm locks the point it will surface at.</summary>
    public const float LockDistanceBlocks = 4f;

    /// <summary>Horizontal distance from the locked point at which the worm breaches.</summary>
    public const float BreachTriggerBlocks = 1.5f;

    /// <summary>Horizontal range inside which the surfacing telegraph (sand puffs) ramps from 0 to full.</summary>
    public const float TelegraphRangeBlocks = 22f;

    /// <summary>Horizontal range inside which the earthquake ramps from 0 to full.</summary>
    public const float ShakeRangeBlocks = 48f;

    /// <summary>How long the worm keeps digging toward where it last saw a target after losing it.</summary>
    public const float TargetMemorySeconds = 4f;

    /// <summary>Seconds with no target before the worm gives up and burrows away.</summary>
    public const float RetreatAfterSeconds = 6f;

    /// <summary>With no target the worm circles where it last knew one, this far out and this fast, until it gives
    /// up.</summary>
    public const float ProwlRadiusBlocks = 8f;
    public const float ProwlSpeed = 9f;

    /// <summary>The longest a retreating worm sinks before it is gone, whatever of it is still above the sand.</summary>
    public const float RetreatMaxSeconds = 6f;

    /// <summary>Seconds of travel between two set pieces that keep the head in place, so they never add up to a worm that
    /// seems stuck.</summary>
    public const float RoamBetweenStandsSeconds = 1.5f;

    // --- Brain: breach and air ---

    /// <summary>How high over the sand a breach carries the head; the leap is as hard as the head's depth asks.</summary>
    public const float BreachRiseBlocks = 11f;

    /// <summary>Height above the sand at which a breach ends and the head is airborne.</summary>
    public const float BreachClearBlocks = 2f;

    /// <summary>Horizontal speed of the airborne head toward its target, calm and at its most furious.</summary>
    public const float AirSpeed = 13f;
    public const float AirSpeedMax = 18f;

    /// <summary>How fast the airborne head's horizontal velocity eases toward its steering.</summary>
    public const float AirSteerRate = 2.5f;

    /// <summary>Extra downward speed per second added to a dive, on top of gravity.</summary>
    public const float DiveAcceleration = 26f;

    /// <summary>Chance, at the apex, to slide rather than dive.</summary>
    public const float SlideChance = 0.45f;

    /// <summary>The chance of repeating the pick it just made is scaled by this.</summary>
    public const float RepeatPickFactor = 0.4f;

    // --- Brain: the dash ---

    /// <summary>Height of the head's center over the sand while it slides (half its body is under).</summary>
    public const float SlideHeightBlocks = 1f;

    /// <summary>Speed of the surface dash, calm and at its most furious.</summary>
    public const float DashSpeed = 15f;
    public const float DashSpeedMax = 20f;

    /// <summary>How fast the dash may turn toward its target, deliberately slow so it can be dodged, calm and at its
    /// most furious.</summary>
    public const float DashTurnDegreesPerSecond = 32f;
    public const float DashTurnMaxDegreesPerSecond = 60f;

    /// <summary>The longest a dash lasts.</summary>
    public const float DashMaxSeconds = 6f;

    // --- Contact ---

    /// <summary>Damage of the head's chomp as it breaches and flies.</summary>
    public const int ChompDamage = 38;

    /// <summary>Upward launch the chomp gives its victim.</summary>
    public const float ChompLift = 11f;

    /// <summary>Sideways shove of the chomp.</summary>
    public const float ChompKnockback = 6f;

    /// <summary>Damage of the dash's contact (any exposed segment).</summary>
    public const int DashDamage = 38;

    /// <summary>Sideways shove of the dash's contact.</summary>
    public const float DashKnockback = 9f;

    /// <summary>Seconds between two contact hits on the same target.</summary>
    public const float ContactCooldownSeconds = 0.8f;

    // --- Look: the mouth, the sand it throws and the quake it makes ---

    /// <summary>Radius of the inner tooth ring at rest, relative to its fully dilated mesh.</summary>
    public const float MouthRestScale = 0.68f;

    /// <summary>How fast the inner ring dilates as the worm changes phase.</summary>
    public const float MouthEaseRate = 7f;

    /// <summary>The petals round the mouth: how far they fold back wide open, how much of that at rest, how fast they
    /// move, and how fast they tremble in a roar.</summary>
    public const float PetalDegrees = 86f;
    public const float PetalRest = 0.1f;
    public const float PetalEaseRate = 11f;
    public const float RoarTrembleHertz = 11f;

    /// <summary>The waves of muscle that run down the body (SandwormPulse): WaveSegments long, their depth a share of the
    /// girth and their speed in segments a second, both from rest to WaveFullSpeed of the head, easing at
    /// WaveEaseRate.</summary>
    public const float WaveSegments = 4.5f;
    public const float WaveRestDepth = 0.025f;
    public const float WaveDepth = 0.1f;
    public const float WaveRestSpeed = 1.6f;
    public const float WaveSpeed = 8f;
    public const float WaveFullSpeed = 12f;
    public const float WaveEaseRate = 4f;

    /// <summary>The lump of sand that climbs from segment ThroatFrom to the mouth before a spit, and the ripple that runs
    /// out from a blow at FlinchSpeed segments a second for FlinchSeconds.</summary>
    public const float ThroatDepth = 0.24f;
    public const float ThroatFrom = 5f;
    public const float FlinchDepth = 0.2f;
    public const float FlinchSpeed = 13f;
    public const float FlinchSeconds = 0.6f;

    /// <summary>The flush of its second phase (sRGB) and how strongly it is mixed in.</summary>
    public static readonly System.Numerics.Vector3 RageColor = new(0.78f, 0.2f, 0.12f);
    public const float RageTint = 0.2f;

    /// <summary>Sand chips a second thrown around the surfacing point when the worm is far from it...</summary>
    public const float TelegraphChipsMin = 6f;

    /// <summary>...rising to this many a second as it reaches the surface.</summary>
    public const float TelegraphChipsMax = 110f;

    /// <summary>Chip speed far from the surface...</summary>
    public const float TelegraphSpeedMin = 1.2f;

    /// <summary>...and at the breach.</summary>
    public const float TelegraphSpeedMax = 5.5f;

    /// <summary>Radius of the churned sand around the surfacing point when far...</summary>
    public const float TelegraphRadiusMin = 1.2f;

    /// <summary>...and at the breach.</summary>
    public const float TelegraphRadiusMax = 3.6f;

    /// <summary>Size of one sand chip.</summary>
    public const float SandChipSize = 0.24f;

    /// <summary>Chips thrown in the ring where the head breaks through.</summary>
    public const int BreachChips = 70;

    /// <summary>Chips thrown where a diving worm goes back under.</summary>
    public const int DiveChips = 36;

    /// <summary>Chips a second kicked up along the surface by each exposed part of a dash.</summary>
    public const float DashChipsPerSecond = 26f;

    /// <summary>The mound that runs over a swimming head: its radius, how high it stands with the head just under the sand and
    /// at the depth it burrows at, how long a column takes to settle, and the chips a second it sheds.</summary>
    public const float MoundRadius = 1.9f;
    public const float MoundHeight = 0.8f;
    public const float MoundHeightDeep = 0.4f;
    public const float MoundSeconds = 0.6f;
    public const float MoundChipsPerSecond = 24f;

    /// <summary>How high the ground is thrown up by an eruption, and the chips a second each pool of quicksand
    /// stirs.</summary>
    public const float EruptHeaveHeight = 1.1f;
    public const float QuicksandChipsPerSecond = 5f;

    /// <summary>Seconds from one rumble of a tunneling worm to the next, and from one scrape of a sliding one.</summary>
    public const float RumbleSeconds = 1.4f;
    public const float SlideSoundSeconds = 1f;

    /// <summary>The camera trauma at full strength of the earthquake of a worm tunneling near it.</summary>
    public const float QuakeStrength = 0.6f;

    /// <summary>The earthquake is full inside this distance of the head...</summary>
    public const float QuakeNearBlocks = 6f;

    /// <summary>...and gone beyond this one.</summary>
    public const float QuakeRangeBlocks = 56f;

    /// <summary>Camera trauma of the breach boom at full strength.</summary>
    public const float BreachShake = 1f;

    /// <summary>Camera trauma of the whole body coming down, and of its roar, at full strength.</summary>
    public const float LandShake = 0.7f;
    public const float RoarShake = 0.55f;

    /// <summary>Camera trauma of one thump pulse at full strength.</summary>
    public const float ThumpShake = 0.35f;

    /// <summary>Seconds between two thump pulses while the summon rumbles.</summary>
    public const float ThumpPulseSeconds = 0.7f;

    // --- Body, damage and reach ---

    /// <summary>Radius of the head in blocks, for what it touches and how deep it lies; a body segment's is this times its
    /// draw scale.</summary>
    public const float HeadRadiusBlocks = 1.5f;

    /// <summary>What a blow finds of a segment (SandwormBody), all at a draw scale of 1: a capsule of HitRadiusBlocks that
    /// reaches HeadReachBlocks ahead of the head's center to its lips, BodyReachBlocks to either end of a body segment and
    /// TailReachBlocks back to the tail's tip.</summary>
    public const float HitRadiusBlocks = 1.7f;
    public const float HeadReachBlocks = 2.9f;
    public const float BodyReachBlocks = 2.1f;
    public const float TailReachBlocks = 2.6f;

    /// <summary>The least height over the sand a blow at a half-buried segment is aimed at.</summary>
    public const float AimOverSandBlocks = 0.3f;

    /// <summary>On a server a swing also lands on the body as it was up to this long ago (SandwormTrail), kept as this many
    /// poses: about what a player sees behind the server.</summary>
    public const float TrailSeconds = 0.3f;
    public const int TrailPoses = 3;

    /// <summary>The share of a blow's damage that lands on a plated body segment instead of the head or the tail, calm and
    /// enraged (the plates have cracked).</summary>
    public const float BodyDamageShare = 0.25f;
    public const float BodyDamageShareEnraged = 0.45f;

    // --- PR-10: the worm past the tower. First guesses. ---
    /// <summary>The sand spit: from a dig at a target at least SpitMinRange off, with its cooldown over, the head
    /// surfaces to SpitHeadHeight over the sand, waits SpitWindupSeconds, lobs SpitBlasts sand blasts SpitIntervalSeconds
    /// apart at SpitSpeed, and digs again. A blast deals SpitDamage and slows the target.</summary>
    public const float SpitMinRange = 14f;
    public const float SpitHeadHeight = 1.5f;
    public const float SpitWindupSeconds = 0.6f;
    public const float SpitIntervalSeconds = 0.35f;
    public const int SpitBlasts = 3;
    public const float SpitSpeed = 20f;
    public const int SpitDamage = 30;
    public const float SpitSlowScale = 0.6f;
    public const float SpitCooldownSeconds = 9f;

    /// <summary>The spit's cooldown at its most furious, and an enraged spit's blasts, fanned SpitSpreadDegrees apart and
    /// led at the running target.</summary>
    public const float SpitCooldownMinSeconds = 4f;
    public const int SpitBlastsEnraged = 5;
    public const float SpitSpreadDegrees = 10f;

    /// <summary>The sand ridge (CB-9): from a dig at a target RidgeMinRange..RidgeMaxRange off, once per
    /// dig at RidgeChance, the burrowed worm drives a ridge of sand along the line to where the target is going and swims
    /// under its front (SandRidge): RidgeLengthBlocks long at RidgeSpeed, a point every RidgeStepBlocks erupting
    /// RidgeDelaySeconds after the front marks it; an eruption throws every target within RidgeRadius up for RidgeDamage. Its cooldown falls from
    /// RidgeCooldownSeconds to RidgeCooldownMinSeconds with the worm's fury.</summary>
    public const float RidgeMinRange = 6f;
    public const float RidgeMaxRange = 18f;
    public const float RidgeChance = 0.45f;
    public const float RidgeLengthBlocks = 18f;
    public const float RidgeSpeed = 13f;
    public const float RidgeStepBlocks = 1f;
    public const float RidgeDelaySeconds = 0.55f;
    public const float RidgeRadius = 1.4f;
    public const float RidgeHeight = 2.2f;
    public const int RidgeDamage = 46;
    public const float RidgeLift = 10f;
    public const float RidgeCooldownSeconds = 10f;
    public const float RidgeCooldownMinSeconds = 6f;

    /// <summary>The tail slam (CB-13): when a dash ends or a dive goes back under with a target within
    /// TailSlamReachBlocks of the tail segment (checked TailSlamPrimeSeconds long), the worm holds still while its tail rises over where the target stood
    /// (the sand churns there) for TailSlamWindupSeconds, then brings it down: every target within TailSlamRadius (and
    /// TailSlamHeight over the sand) takes TailSlamDamage as a heavy blow, which only a raised shield turns, and is thrown
    /// TailSlamKnockback back. The worm digs on TailSlamRecoverSeconds later.</summary>
    public const float TailSlamReachBlocks = 7f;
    public const float TailSlamPrimeSeconds = 0.25f;
    /// <summary>The tail itself: it rises TailRiseBlocks over the marked point, falls on it in the last TailFallSeconds of the
    /// windup and lies there TailLieSeconds.</summary>
    public const float TailRiseBlocks = 8f;
    public const float TailFallSeconds = 0.14f;
    public const float TailLieSeconds = 0.3f;
    public const float TailSlamWindupSeconds = 0.9f;
    public const float TailSlamRecoverSeconds = 0.5f;
    public const float TailSlamRadius = 2.4f;
    public const float TailSlamHeight = 3f;
    public const int TailSlamDamage = 54;
    public const float TailSlamKnockback = 9f;

    /// <summary>The encircle (CB-13, enraged only): from a dig at a target RingMinRange..RingMaxRange
    /// off and off its cooldown, the worm circles the target under the sand CircleRadiusBlocks out for CircleSeconds at
    /// CircleTurnsPerSecond, and goes on round while a ring of eruptions (SandRing) closes in on where the target stood,
    /// RingSteps rings from RingStartRadius down to RingEndRadius, one every RingStepSeconds,
    /// RingPoints round each less a gap of RingGapDegrees; each point erupts RingDelaySeconds after its ring is marked
    /// and throws every target within RingRadius up for RingDamage, once a ring. Its cooldown falls from
    /// RingCooldownSeconds to RingCooldownMinSeconds with the worm's fury.</summary>
    public const float RingMinRange = 3f;
    public const float RingMaxRange = 16f;
    public const float CircleRadiusBlocks = 7f;
    public const float CircleSeconds = 2.4f;
    public const float CircleTurnsPerSecond = 0.35f;
    public const float RingStartRadius = 7f;
    public const float RingEndRadius = 1f;
    public const int RingSteps = 5;
    public const float RingStepSeconds = 0.45f;
    public const int RingPoints = 18;
    public const float RingGapDegrees = 60f;
    public const float RingDelaySeconds = 0.55f;
    public const float RingRadius = 1.3f;
    public const float RingHeight = 2.2f;
    public const int RingDamage = 44;
    public const float RingLift = 9f;
    public const float RingCooldownSeconds = 14f;
    public const float RingCooldownMinSeconds = 9f;

    /// <summary>The call: from a dig at a target within CallMaxRange, first after CallFirstSeconds of the hunt, the head rears
    /// CallHeadHeight over the sand (easing at CallRiseRate), drums until CallRoarSeconds, roars, and at CallEmergeSeconds
    /// CallScarabs giant scarabs dig themselves out of the mounds marked CallMinRadius and CallMaxRadius round its target
    /// (CallMoundRadius wide, on the sand up to CallMoundSearch blocks over or under the worm's own surface). It
    /// digs on at CallSeconds. None while more than CallLeftOver of its last brood live; its cooldown falls from
    /// CallCooldownSeconds to CallCooldownMinSeconds with the worm's fury. The neck rises over RearSeconds, bent
    /// RearPitchDegrees down behind the head and RearBendDegrees more each segment.</summary>
    public const float CallMaxRange = 26f;
    public const float CallFirstSeconds = 13f;
    public const float CallHeadHeight = 5.5f;
    public const float CallRiseRate = 5f;
    public const float CallRoarSeconds = 1.1f;
    public const float CallEmergeSeconds = 1.7f;
    public const float CallSeconds = 2.6f;
    public const int CallScarabs = 3;
    public const int CallLeftOver = 1;
    public const float CallMinRadius = 6f;
    public const float CallMaxRadius = 8.5f;
    public const float CallMoundRadius = 1.1f;
    public const int CallMoundSearch = 4;
    public const float CallCooldownSeconds = 28f;
    public const float CallCooldownMinSeconds = 20f;
    public const float RearSeconds = 0.6f;
    public const float RearPitchDegrees = 15f;
    public const float RearBendDegrees = 32f;

    /// <summary>The leap: from a dig at a target LeapMinRange..LeapMaxRange off, once a dig at LeapChance and first after
    /// LeapFirstSeconds, the head draws up to LeapHeadHeight for LeapWindupSeconds, then the body flies LeapFlightSeconds
    /// through one arc to where the target will be (led by LeapLeadShare of the flight), chomping with its head, and goes under
    /// there with the dive shockwave.</summary>
    public const float LeapMinRange = 9f;
    public const float LeapMaxRange = 22f;
    public const float LeapChance = 0.5f;
    public const float LeapFirstSeconds = 8f;
    public const float LeapHeadHeight = 1.6f;
    public const float LeapWindupSeconds = 0.8f;
    public const float LeapFlightSeconds = 1.6f;
    public const float LeapLeadShare = 0.6f;
    public const float LeapCooldownSeconds = 13f;
    public const float LeapCooldownMinSeconds = 8f;

    /// <summary>The quicksand: from a dig at a target QuicksandMinRange..QuicksandMaxRange off, first after
    /// QuicksandFirstSeconds, the head comes up to QuicksandHeadHeight, swells for QuicksandWindupSeconds and heaves a glob
    /// at the marked spot, covering QuicksandGlobSpeed blocks a second but in the air QuicksandMinFlightSeconds at least (two enraged, QuicksandSpreadBlocks apart), digging on
    /// QuicksandRecoverSeconds later. The sand it lands on is soft QuicksandRadius round for QuicksandSeconds: whoever stands
    /// in it is slowed, again every QuicksandTickSeconds for QuicksandSlowScale of the effect's time. At most QuicksandPools
    /// are there at once.</summary>
    public const float QuicksandMinRange = 7f;
    public const float QuicksandMaxRange = 26f;
    public const float QuicksandFirstSeconds = 12f;
    public const float QuicksandHeadHeight = 2.4f;
    public const float QuicksandWindupSeconds = 1f;
    public const float QuicksandRecoverSeconds = 0.5f;
    public const float QuicksandGlobSpeed = 17f;
    public const float QuicksandMinFlightSeconds = 0.8f;
    public const float QuicksandSpreadBlocks = 5.5f;
    public const float QuicksandRadius = 3.2f;
    public const float QuicksandHeight = 1f;
    public const float QuicksandSeconds = 9f;
    public const float QuicksandTickSeconds = 0.3f;
    public const float QuicksandSlowScale = 0.25f;
    public const int QuicksandPools = 4;
    public const float QuicksandCooldownSeconds = 17f;
    public const float QuicksandCooldownMinSeconds = 11f;

    /// <summary>The coil (enraged only): from a dig at a target CoilMinRange..CoilMaxRange off, first after CoilFirstSeconds,
    /// the worm runs round its target on the sand at CoilSpeed for CoilSeconds, CoilRadiusBlocks out and drawing in to
    /// CoilEndRadiusBlocks (easing at CoilRadiusRate), its body the wall: its touch hurts from CoilGraceSeconds on. The ring
    /// drifts after its target at CoilDriftSpeed and is broken off once that is CoilEscapeBlocks from its center.</summary>
    public const float CoilMinRange = 3f;
    public const float CoilMaxRange = 13f;
    public const float CoilFirstSeconds = 9f;
    public const float CoilSpeed = 13f;
    public const float CoilSeconds = 5f;
    public const float CoilRadiusBlocks = 8f;
    public const float CoilEndRadiusBlocks = 6.8f;
    public const float CoilRadiusRate = 2f;
    public const float CoilGraceSeconds = 0.6f;
    public const float CoilDriftSpeed = 1.5f;
    public const float CoilEscapeBlocks = 11f;
    public const float CoilCooldownSeconds = 22f;
    public const float CoilCooldownMinSeconds = 14f;

    /// <summary>The dive shockwave: where the diving head goes back under, every target on the ground within
    /// DiveShockRadius (and DiveShockHeight over the sand) takes DiveShockDamage and is thrown out; a jump dodges it.</summary>
    public const float DiveShockRadius = 6f;
    public const float DiveShockHeight = 2.2f;
    public const int DiveShockDamage = 50;
    public const float DiveShockKnockback = 8f;

    /// <summary>Under this health share the worm is enraged (its phase 2): a dive breaches again at once at the target, up
    /// to EnragedChainBreaches times in a row, its dash turns EnrageTurnFactor times faster and its spit fans out.</summary>
    public const float EnrageShare = 0.5f;
    public const float EnrageTurnFactor = 1.7f;
    public const int EnragedChainBreaches = 2;

    /// <summary>sRGB of the sparks a deflected blow throws off a body plate.</summary>
    public static readonly System.Numerics.Vector3 DeflectSparkColor = new(1f, 0.85f, 0.45f);

    /// <summary>The worm hunts a target only within this horizontal distance.</summary>
    public const float HuntRadiusBlocks = 96f;

    /// <summary>Past this horizontal distance from every target the worm retreats and is gone.</summary>
    public const float DespawnRadiusBlocks = 160f;

    /// <summary>How far from the desert the worm may stray before it gives up and retreats: it burrows through any
    /// ground, but not far from its home biome.</summary>
    public const float DesertLeaveBlocks = 48f;

    /// <summary>Seconds the worm's death plays before it is removed.</summary>
    public const float DeathSeconds = 4.5f;

    /// <summary>The death, in shares of it: the head rears DeathRiseBlocks up (easing at DeathRiseRate) and sways DeathSways
    /// times at up to DeathSwaySpeed until DeathFallStart, then drops within DeathFallShare, while the body comes to lie on the
    /// sand (easing at DeathLieRate); from CollapseStart on the segments fall in one after another, tail first, each over
    /// CollapseShare, CollapseSinkBlocks down.</summary>
    public const float DeathRiseBlocks = 4.5f;
    public const float DeathRiseRate = 9f;
    public const float DeathSways = 2.5f;
    public const float DeathSwaySpeed = 3.5f;
    public const float DeathFallStart = 0.4f;
    public const float DeathFallShare = 0.1f;
    public const float DeathLieRate = 5f;
    public const float CollapseStart = 0.48f;
    public const float CollapseShare = 0.18f;
    public const float CollapseSinkBlocks = 1.3f;
}
