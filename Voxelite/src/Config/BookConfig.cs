namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Codex Arcana, the held book of the new magic (<c>Magic/Book</c>): how long a scan is held and how far it
/// reaches, what the server allows a client's clock, when a moment counts as present, and the timings of the book's
/// page (the ink, the rising aspects, the page turn). The values are first guesses.
/// </summary>
public static class BookConfig
{
    /// <summary>Seconds the button is held on one thing for its scan to complete.</summary>
    public const float ScanSeconds = 1.1f;

    /// <summary>A hold let go sooner than this, having scanned nothing, is a short click: it opens the book's menu.</summary>
    public const float ShortClickSeconds = 0.28f;

    /// <summary>How many times faster than it fills a scan's progress drains once the button is let go or the look
    /// leaves the thing.</summary>
    public const float UndoFactor = 4f;

    /// <summary>How far away a mob can be scanned, in blocks (a block or plant: <c>World.InteractionReach</c>).</summary>
    public const float MobReach = 20f;

    /// <summary>How far each mob's hitbox is grown for the holder's own pick.</summary>
    public const float MobMargin = 0.2f;

    /// <summary>How far it is grown for the server's pick, on top of that: a mob moves between a client's mirror and
    /// the server's world.</summary>
    public const float ServerMobSlack = 1.5f;

    /// <summary>Seconds of a hold the server forgives a client (clock jitter and the way there).</summary>
    public const float ServerSlackSeconds = 0.25f;

    /// <summary>The sun light at the eye (0..1) from which a holder stands under the open sky.</summary>
    public const float OpenSkyLight = 0.8f;

    /// <summary>Seconds after a bolt for which its strike can still be scanned.</summary>
    public const float LightningRecentSeconds = 6f;

    /// <summary>The storm, snow and dust at the eye (0..1) from which their moments are present.</summary>
    public const float StormStrength = 0.35f;
    public const float SnowStrength = 0.2f;
    public const float DustStrength = 0.25f;

    /// <summary>How visible the aurora must be (0..1).</summary>
    public const float AuroraVisibility = 0.3f;

    /// <summary>How dark the night must be for a moon's moment (0..1, <c>DayCycle.NightFactor</c>).</summary>
    public const float MoonNight = 0.8f;

    /// <summary>How far the moon's phase may be from full (or new), as a share of the cycle.</summary>
    public const float MoonPhaseWindow = 0.07f;

    /// <summary>Blocks below sea level from which a sunless eye is deep in a cave.</summary>
    public const int DeepCaveDepth = 32;

    /// <summary>Water cells in the eye's column from which a swimmer is in deep water.</summary>
    public const int DeepOceanCells = 12;

    /// <summary>How far a waterfall is seen from, in blocks, and how many falling cells make one.</summary>
    public const float WaterfallReach = 24f;
    public const int WaterfallHeight = 4;

    /// <summary>The first hell layer that counts as deep (0 is the one under the barrier).</summary>
    public const int DeepHellLayer = 1;

    // ---- The page ----

    /// <summary>The share of a scan's hold spent drawing the picture; the rest lets the aspects rise.</summary>
    public const float InkShare = 0.7f;

    /// <summary>Seconds a page turn takes.</summary>
    public const float PageTurnSeconds = 0.55f;

    /// <summary>Seconds the burst on the page lasts when an aspect is learned.</summary>
    public const float LearnedBurstSeconds = 1.2f;

    /// <summary>Seconds between two lifts of the idle page corner, and how long one lasts.</summary>
    public const float CornerLiftEverySeconds = 5.5f;
    public const float CornerLiftSeconds = 1.6f;

    /// <summary>The burst's color on another player's book (sRGB): whose aspect it was is their own study's.</summary>
    public static readonly System.Numerics.Vector3 InkGlowSrgb = new(0.93f, 0.78f, 0.42f);

    /// <summary>Seconds the shimmer over a block not studied yet takes to come, and to go again.</summary>
    public const float GlowInSeconds = 0.6f;
    public const float GlowOutSeconds = 0.35f;

    /// <summary>Seconds a finished scan's page (the picture and its aspects, or "already studied") stays up.</summary>
    public const float ResultSeconds = 2.2f;
}
