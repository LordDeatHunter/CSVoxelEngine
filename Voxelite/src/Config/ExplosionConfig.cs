namespace VoxelEngine.Config;

/// <summary>Tuning of every explosion (<c>Simulation/Explosives</c>). How far one reaches and how hard it hits is each
/// explosive's own data (<see cref="Content.ExplosiveProfile"/>); these are the rules they share.</summary>
public static class ExplosionConfig
{
    /// <summary>The blast radius everything that grows with a blast (its shake, sound, smoke and noise) is tuned at:
    /// dynamite's.</summary>
    public const float ReferenceRadius = 4f;

    /// <summary>The largest radius an explosive may declare.</summary>
    public const float MaxRadius = 16f;

    /// <summary>The chance each natural block a blast clears drops what mining it would: a blast opens rock fast, but
    /// scatters most of it to dust, so ore is still best dug by hand. A player's own build always drops, and so does a
    /// block popped for losing its support.</summary>
    public const float BlastDropChance = 0.3f;

    /// <summary>What a blast drops is heaped by kind, everything within this share of its radius of a pile's first item, so
    /// a large one leaves no more piles than a small one.</summary>
    public const float LootPileShare = 0.5f;

    /// <summary>The fuse of an explosive another blast set off, drawn between the two, so a row of them ripples.</summary>
    public const float ChainFuseMinSeconds = 0.2f;
    public const float ChainFuseMaxSeconds = 0.5f;

    /// <summary>The cells of blast sphere one frame clears before the charges still due wait for the next: a stack of
    /// dynamite goes off together, large charges one a frame.</summary>
    public const int BlastCellsPerFrame = 2500;

    /// <summary>A stick's flight: the share of an impact it bounces back with, the slowest impact that bounces, the share of
    /// its level speed a bounce off the ground leaves, and how fast rolling takes the rest, per second.</summary>
    public const float StickRestitution = 0.32f;
    public const float StickBounceMinSpeed = 2.2f;
    public const float StickGroundGrip = 0.65f;
    public const float StickRollDrag = 2.4f;

    /// <summary>A stick's look: radians per second it turns end over end in the air and, per block rolled, about the
    /// vertical on the ground; how fast it lies down once there; the last seconds of its fuse it flashes through.</summary>
    public const float StickGroundSeconds = 0.1f;
    public const float StickTumbleRate = 11f;
    public const float StickRollTurn = 2.2f;
    public const float StickSettleRate = 16f;
    public const float StickFlashSeconds = 1f;

    /// <summary>A burning block's look: how white it flashes, the blinks a second of a long fuse, how many more come at its
    /// end and over how many seconds they rush in, and how brightly its spark lights the ground.</summary>
    public const float PrimedFlash = 0.12f;
    public const float PrimedBlinksPerSecond = 1.2f;
    public const float PrimedRushBlinks = 12f;
    public const float PrimedRushSeconds = 1f;
    public const float PrimedLight = 0.9f;

    /// <summary>How far the hiss of a burning block is heard, in blocks.</summary>
    public const float PrimedHissRangeBlocks = 24f;

    /// <summary>How fast a client's copy of a stick closes the gap to where the server has it, per second, and the gap past
    /// which it jumps there instead.</summary>
    public const float StickCatchUpRate = 9f;
    public const float StickCatchUpMaxBlocks = 6f;

    /// <summary>How long a client goes on showing a stick it threw that the server has not listed.</summary>
    public const float StickPredictSeconds = 1.5f;

    /// <summary>How strongly the spark on a lit fuse glows, how brightly it lights the ground, and the sparks and smoke it
    /// throws: how many a second and how big against a campfire's.</summary>
    public const float StickGlow = 2.2f;
    public const float StickLight = 0.55f;
    public const float FuseSparksPerSecond = 26f;
    public const float FuseSmokePerSecond = 9f;
    public const float FuseSparkScale = 0.6f;
    public const float FuseSmokeScale = 0.45f;

    /// <summary>How far a blast is felt and heard, in blocks per block of its radius.</summary>
    public const float ReachPerRadius = 12f;

    /// <summary>The camera trauma beside a blast of <see cref="ReferenceRadius"/> or more; a smaller one shakes less.</summary>
    public const float ShakeStrength = 1f;

    /// <summary>A bigger blast sounds deeper: its pitch is its size against <see cref="ReferenceRadius"/> to this power, held
    /// between the two.</summary>
    public const float PitchPower = -0.35f;
    public const float PitchMin = 0.6f;
    public const float PitchMax = 1.25f;

    /// <summary>Sprite sizes relative to the strips at the reference radius. The flash reaches past the fireball.</summary>
    public const float FlashScale = 4.8f;
    public const float FireballScale = 4f;
    public const float SmokeScale = 2.65f;

    /// <summary>Initial upward speed of the fireball in blocks per second at the reference radius.</summary>
    public const float FireballLift = 3.5f;

    /// <summary>Peak light in campfires at the reference radius and the share of the fireball's life it lasts.</summary>
    public const float FireballLight = 2.4f;
    public const float FireballLightShare = 0.64f;

    /// <summary>Smoke flies out from the center in a rising shell, then slows under the strip's drag.</summary>
    public const float SmokeSpeed = 12f;
    public const int SmokePuffs = 9;
    public const int MinSmokePuffs = 4;
    public const int MaxSmokePuffs = 18;

    public const int Sparks = 40;
    public const int MaxSparks = 120;
    public const float SparkSpeed = 9f;
    public const float SparkSize = 0.09f;
}
