using System;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the Lost Garden's two bosses, the Old Bloom and the Antlered One (<c>Entities/GardenMobs/</c>): their bodies,
/// their fights' pace, and each attack's announced time, reach and damage. An array indexed by phase holds one value per
/// Old Bloom phase (1 + its dead hearts); one of two values is the Antlered One's calm and enraged pace. Damages are tuned
/// for the magmasteel kit (zone 8 of the progression ladder).
/// </summary>
public static class GardenBossConfig
{
    // --- Both ---

    /// <summary>The health each player past the first adds, as a share of the base pool, and the most that count.</summary>
    public const float HealthPerExtraPlayer = 0.6f;
    public const int MaxScaledPlayers = 6;

    public const float BossBarRangeBlocks = 48f;

    /// <summary>A fighter this near the middle of the hall wakes a sleeping boss (so does a blow on it).</summary>
    public const float WakeRadius = 17f;

    /// <summary>Seconds the hall must stand empty before a boss heals and sleeps again.</summary>
    public const float ResetSeconds = 9f;

    /// <summary>No mark strikes sooner than this after it was laid; the Old Bloom's whip alone has a lower floor
    /// (<see cref="WhipMinAnnounceSeconds"/>).</summary>
    public const float MinAnnounceSeconds = 0.8f;

    /// <summary>A fighter whose feet are this far under or over the floor is in a floor blow's band.</summary>
    public const float BandBelow = 1.5f;
    public const float BandAbove = 2.6f;

    /// <summary>A fighter's own width past the band a wave or a vine draws.</summary>
    public const float BodySlack = 0.3f;

    /// <summary>A wave or a sweeping vine catches feet this low: a grounded fighter's (on the floor or a low step), and one in
    /// the air that has not jumped high enough.</summary>
    public const float WaveGroundedHeight = 1.6f;
    public const float WaveAirborneHeight = 0.4f;

    /// <summary>Seconds one fighter is spared after thorns pricked them.</summary>
    public const float ThornTickSeconds = 0.8f;

    // --- The boulder fall (BoulderFall): a shockwave ring over the floor, then boulders on marked discs ---

    /// <summary>Blocks per second the ring runs out at, and how far.</summary>
    public const float ShockwaveSpeed = 9.5f;
    public const float ShockwaveReach = 24f;
    /// <summary>The half width of the band struck, in blocks, its middle where the raised floor's crest is; the ring that
    /// warns of a wave is as wide.</summary>
    public const float ShockwaveHalfWidth = 0.45f;
    /// <summary>The last seconds before a wave starts, in which that ring runs from its origin out to its reach.</summary>
    public const float ShockwaveWarnSeconds = 0.8f;

    public const float BoulderRadius = 1.7f;
    /// <summary>Seconds from the shock to the first boulder's strike, and from each boulder to the next.</summary>
    public const float BoulderFirstSeconds = 1.5f;
    public const float BoulderGapSeconds = 0.16f;
    /// <summary>Blocks per second squared a boulder falls at.</summary>
    public const float BoulderGravity = 30f;
    /// <summary>The least room between two boulders' centers, in blocks.</summary>
    public const float BoulderSpacing = 3f;
    /// <summary>The most boulders one fall drops: the rig has a part for each.</summary>
    public const int BoulderMax = 14;

    // --- The rocks a dead heart shakes loose (BoulderFall.Shed), wave after wave while the Old Bloom recovers ---

    /// <summary>How long new rocks keep coming loose, and the seconds from one wave to the next.</summary>
    public const float RockFallSeconds = 3f;
    public const float RockWaveSeconds = 0.5f;
    /// <summary>The rocks of one wave, half of them at the most under fighters. Those of the waves still in the air
    /// together stay under <see cref="BoulderMax"/>.</summary>
    public const int RocksPerWave = 4;
    /// <summary>Seconds from a rock's disc to its strike: the fall from the ceiling and a trickle of dust before it.</summary>
    public const float RockLeadSeconds = 1.15f;

    // --- The Old Bloom ---

    public const int Hearts = 3;
    public const float BloomHeight = 5.4f;
    public const float BloomHalfExtent = 1.5f;
    /// <summary>Where the hearts sit: this far from the stalk's middle and this high over the floor.</summary>
    public const float HeartRadius = 1.3f;
    public const float HeartHeight = 1.9f;
    /// <summary>Half the edge of the box a blow at an open heart must reach, a little more than the heart itself.</summary>
    public const float HeartHalfExtent = 0.8f;

    /// <summary>Boulders a quake drops at full health and near death.</summary>
    public const int BloomBouldersWhole = 4;
    public const int BloomBouldersDying = 12;

    public static readonly float[] BloomRestSeconds = [8f, 7.5f, 7f];
    // Every time below drops with each dead heart, and no warning goes under MinAnnounceSeconds (the whip's under its own)
    public static readonly float[] BloomRecoverSeconds = [0.45f, 0.3f, 0.15f];
    /// <summary>How much of its authored length the wind-up of an attack's clip plays for.</summary>
    public static readonly float[] BloomWindupFactor = [0.9f, 0.78f, 0.66f];

    public static readonly int[] WhipWaves = [3, 4, 5];
    public static readonly float[] WhipGapSeconds = [0.55f, 0.45f, 0.35f];
    public static readonly float[] WhipAnnounceSeconds = [0.7f, 0.6f, 0.5f];
    /// <summary>The floor of the whip's warnings: time to see one and walk out of its disc, none to stand and think.</summary>
    public const float WhipMinAnnounceSeconds = 0.5f;
    public const float WhipRadius = 1.6f;

    // The barrage at whoever keeps away (BloomBarrage), beside the attacks of its turn: a root under them, then a few more
    // round that spot
    /// <summary>How far from the stalk a fighter draws it: past the sweep of its first phase, far past a blade.</summary>
    public const float BarrageFar = 10.5f;
    public const float BarrageFirstSeconds = 4f;
    public static readonly float[] BarrageSeconds = [9f, 7.5f, 6f];
    public static readonly float[] BarrageAnnounceSeconds = [1f, 0.9f, 0.8f];
    /// <summary>The seconds from one root of a volley to the next.</summary>
    public const float BarrageGapSeconds = 0.3f;
    /// <summary>The roots that follow the first, and how far from it they come up: their discs all but touch.</summary>
    public const int BarrageRoundLeast = 3;
    public const int BarrageRoundMost = 4;
    public const float BarrageRing = 2.6f;
    /// <summary>The most fighters one barrage goes for; the others are first the next time.</summary>
    public const int BarrageFighters = 2;

    public static readonly float[] SweepLeadSeconds = [1.15f, 1f, 0.85f];
    /// <summary>Seconds from one arm coming over a spot to the next: a jump and time to land and jump again, however many
    /// arms there are. A whole turn takes one of these for each arm.</summary>
    public static readonly float[] SweepPassSeconds = [3f, 1.4f, 1f];
    /// <summary>The links of one arm, by phase, and how long one is: 8.8, 12.4 and 16 blocks from the stalk's middle. The
    /// rig has a part for every link of the last phase's arms.</summary>
    public static readonly int[] SweepLinks = [4, 6, 8];
    public const float SweepLinkBlocks = 1.8f;
    public const float SweepInner = 1.6f;
    /// <summary>Seconds one fighter is spared after an arm hit them.</summary>
    public const float SweepSpareSeconds = 0.5f;
    /// <summary>How far behind its root the vine's tip trails, in radians.</summary>
    public const float SweepTrailRadians = 0.16f;
    /// <summary>The wedge of floor marked ahead of the vine, in radians.</summary>
    public const float SweepWarnRadians = 0.7f;

    public const float QuakeRadius = 4.6f;

    /// <summary>The spare roots a wave throws up beside the ones under the fighters.</summary>
    public const int WhipSpares = 2;

    public static readonly int[] SeedCount = [4, 4, 6];
    public static readonly float[] SeedFlightSeconds = [1.2f, 1.05f, 0.9f];
    public const float SeedArcBlocks = 5f;
    public const float ThornRadius = 1.6f;
    public const float ThornPatchSeconds = 6f;
    public const int ThornPatchMax = 8;

    public const int SpokeLines = 5;
    public const int SpokeSegments = 4;
    public const float SpokeInner = 2.4f;
    public const float SpokeSegmentLength = 3.6f;
    public const float SpokeHalfWidth = 0.95f;
    public static readonly float[] SpokeAnnounceSeconds = [1.1f, 0.95f, 0.82f];
    public const float SpokeStepSeconds = 0.16f;

    // --- What the Old Bloom lets out as its petals open: drift spores in a burst, spitter blooms round its stalk ---

    /// <summary>The spores and the blooms of one opening by phase; more players add spores one for one, blooms one for
    /// two.</summary>
    public static readonly int[] BurstSpores = [4, 5, 6];
    public static readonly int[] BurstBlooms = [1, 2, 2];
    /// <summary>Where a spore leaves the stalk, out from its middle and over the floor, and how fast, out and up.</summary>
    public const float BurstRadius = 1.8f;
    public const float BurstHeight = 2.6f;
    public const float BurstSpeed = 14f;
    public const float BurstLift = 2f;
    /// <summary>How far from the stalk's middle a bloom comes up: past whoever stands at a heart.</summary>
    public const float BurstBloomNear = 4.5f;
    public const float BurstBloomFar = 6.5f;
    /// <summary>A leaf of its cover that was struck sways again only after this long: longer than two snapshots, since a
    /// client sees each sway as one flipped bit.</summary>
    public const float LeafRestrikeSeconds = 0.25f;
    /// <summary>It opens again with up to this many of the mobs it let out still alive, and one more for every so many
    /// players past the first.</summary>
    public const int OpenWithAdds = 2;
    public const int OpenWithAddsPlayers = 2;

    // --- The Antlered One ---

    public const float AntleredHeight = 4.2f;
    public const float AntleredHalfExtent = 1.4f;
    /// <summary>How near the middle of its body may come to a wall or a pillar: its brow touches there, the
    /// crowns of its lowered antlers in the stone.</summary>
    public const float AntleredClearance = 3.8f;

    /// <summary>The share of a blow that lands from the front, a side and behind.</summary>
    public const float FrontDamageShare = 0.1f;
    public const float SideDamageShare = 0.5f;
    /// <summary>The half angles of the front and the back about its heading, in degrees; the rest is its sides.</summary>
    public const float FrontHalfAngleDegrees = 55f;
    public const float BackHalfAngleDegrees = 60f;

    /// <summary>The health share it rages under.</summary>
    public const float EnrageShare = 0.5f;

    public const float WalkClipSpeed = 3.4f;
    public const float GallopClipSpeed = 15f;
    public static readonly float[] StalkSpeed = [3.4f, 4.2f];
    /// <summary>Radians per second it turns: slow enough to run round it.</summary>
    public static readonly float[] TurnRate = [1.3f, 1.6f];
    public static readonly float[] AttackGapSeconds = [1.5f, 1f];
    /// <summary>How much longer than authored a wind-up plays before it rages.</summary>
    public const float CalmWindupFactor = 1.2f;
    /// <summary>It walks no nearer to the fighter it stalks than this.</summary>
    public const float StalkBlocks = 4.2f;

    public static readonly float[] ChargeSpeed = [15f, 18f];
    /// <summary>How far past its mark a charge runs when nothing stops it.</summary>
    public const float ChargeOvershoot = 7f;
    public const float ChargeMaxBlocks = 34f;
    public const float ChargeMinBlocks = 6.5f;
    public const float ChargeHalfWidth = 1.7f;
    /// <summary>How far ahead of and behind its middle the running body strikes.</summary>
    public const float ChargeBodyBlocks = 3.2f;
    /// <summary>The most seconds it turns toward its aim before it attacks whatever it faces.</summary>
    public const float SquareSeconds = 2.4f;
    public const float FaceToleranceRadians = 0.09f;
    /// <summary>Seconds its antlers stay stuck after it ran into a pillar or a wall.</summary>
    public static readonly float[] StuckSeconds = [6f, 5f];
    /// <summary>Boulders a crash drops, calm and enraged.</summary>
    public static readonly int[] CrashBoulders = [6, 9];
    public const float CrashWaveLeadSeconds = 0.9f;

    public const float AntlerReach = 6f;
    public const float AntlerHalfAngleDegrees = 62f;
    public const float AntlerAimHalfAngleDegrees = 45f;

    public const float StompAhead = 1.6f;
    public const float StompRadius = 3.2f;
    public const int StompSegments = 5;
    /// <summary>The angle between two root lines of an enraged stomp, which raises three.</summary>
    public const float StompFanDegrees = 24f;
    /// <summary>Seconds after the hooves come down that the first roots break the floor.</summary>
    public const float StompRootSeconds = 0.25f;

    /// <summary>One attack in this many is a leap onto somebody, calm and enraged, so never two in a row.</summary>
    public static readonly int[] LeapEvery = [4, 3];
    /// <summary>How high its hooves rise in the middle of a leap, and the room it keeps from them up to the ceiling: its
    /// antlers at their highest. Under a ceiling that leaves less than the least height it does not leap.</summary>
    public const float LeapHeight = 6f;
    public const float LeapHeadroom = 9.8f;
    public const float LeapLeastHeight = 1.5f;
    public const float LeapMaxBlocks = 26f;
    /// <summary>How far round its middle it needs open floor, along its way and where it lands.</summary>
    public const float LeapRoom = 1.7f;
    public const float LeapRadius = 4f;
    /// <summary>Boulders its landing shakes loose, calm and enraged.</summary>
    public static readonly int[] LeapBoulders = [4, 7];
    /// <summary>How fast a mirror that first hears of a leap closes the gap to it, per second.</summary>
    public const float LeapCatchUpRate = 10f;
    /// <summary>How fast a body that dies in the air comes down, in blocks per second.</summary>
    public const float DeadFallSpeed = 16f;

    public const float KickReach = 5.6f;
    /// <summary>The half angle of what counts as behind it, of its kick and of the kick's wave: all of the back, so whoever
    /// makes it kick is struck by one or the other.</summary>
    public const float KickHalfAngleDegrees = BackHalfAngleDegrees;
    /// <summary>How far from its middle somebody behind it still makes it kick: past the kick, within its wave.</summary>
    public const float BehindBlocks = 8f;
    /// <summary>How long somebody may stay behind it before it kicks, and how long they may be out of there before the
    /// count of it runs down.</summary>
    public const float KickPatienceSeconds = 2.5f;
    public const float KickGraceSeconds = 1.5f;
    /// <summary>How far from its middle its hind hooves land, from where the kick's wave starts, and how far that runs.</summary>
    public const float KickWaveStart = 1.8f;
    public const float KickWaveReach = 15f;

    /// <summary>The batches of room mobs it bellows for, calm and enraged: the seconds from one to the next, however the
    /// last one fared, and the boars and spores of each. More players add spores one for one, boars one for two.</summary>
    public const float FirstBatchSeconds = 4f;
    public static readonly float[] BatchSeconds = [22f, 17f];
    public static readonly int[] BatchBoars = [1, 2];
    public static readonly int[] BatchSpores = [2, 2];
    /// <summary>The most of them alive at once, and how many more each player past the first allows. A batch that is due
    /// waits until <see cref="BatchLeastRoom"/> fit under it.</summary>
    public static readonly int[] BatchCap = [5, 6];
    public const int BatchCapPerPlayer = 2;
    public const int BatchLeastRoom = 2;

    // --- The mobs either calls (GardenAdds) ---

    /// <summary>One nobody killed withers after this long, so none can hold a fight up for good.</summary>
    public const float AddLifeSeconds = 45f;
    /// <summary>So does one that has been outside the hall this long.</summary>
    public const float AddStraySeconds = 4f;
    /// <summary>The height over the floor a called spore keeps to: its band ends within a sword's reach.</summary>
    public const float AddSporeHeight = 2.6f;

    /// <summary>The value of a calm and enraged pair or of a phase's list for <paramref name="step"/> (from 0).</summary>
    public static T At<T>(T[] values, int step) => values[Math.Clamp(step, 0, values.Length - 1)];
}
