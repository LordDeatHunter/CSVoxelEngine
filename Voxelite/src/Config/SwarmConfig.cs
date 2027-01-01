namespace VoxelEngine.Config;

/// <summary>
/// The swarms a weapon calls (<see cref="Simulation.Swarms.SwarmManager"/>): how many may live, what their bites are worth
/// and how they fly, and how each insect of one is shown (<see cref="Particles.Swarms.SwarmFlock"/>).
/// </summary>
public static class SwarmConfig
{
    // --- How many insects live at once: a call past a cap brings only as many as there is room for ---
    public const int MaxPerPlayer = 36;
    public const int MaxInWorld = 160;

    // --- Bites. Every insect bites BitesEach times, a whole swarm's bites landing together as one hit ---
    /// <summary>What one bite deals; a swarm's fractions are carried over to its next hit.</summary>
    public const float BiteDamage = 0.5f;
    public const int BitesEach = 3;
    public const float BiteGapSeconds = 0.6f;
    /// <summary>The least time between two hurt sounds a swarm's bites draw from one mob.</summary>
    public const double BiteSoundGapSeconds = 1.5;
    /// <summary>How near the middle of a swarm must come to a body's side to bite, in blocks.</summary>
    public const float BiteReach = 0.7f;

    // --- The search: how far round the strike (or a prey just killed) the next one is looked for, and how often ---
    public const float HuntRadius = 9f;
    public const float HuntGapSeconds = 0.25f;

    // --- How long it lasts, in seconds: after the arrow, with nothing to bite, from call to end at the most, fading ---
    public const float FollowSeconds = 4f;
    public const float IdleSeconds = 2.5f;
    public const float LifeSeconds = 12f;
    public const float FadeSeconds = 0.6f;

    // --- Its flight, in blocks per second (scarabs run) and how quickly it turns, a share a second ---
    public const float FollowSpeed = 24f;
    public const float LocustSpeed = 11f;
    public const float ScarabSpeed = 7f;
    public const float Steering = 7f;
    /// <summary>How fast it goes up a wall in its way.</summary>
    public const float ClimbSpeed = 6f;
    /// <summary>Half the edge of the box a swarm is swept through the world as.</summary>
    public const float HalfExtent = 0.18f;
    /// <summary>How far from the struck body scarabs dig themselves out, in blocks from its side.</summary>
    public const float ScarabRise = 0.8f;

    // --- The wire ---
    public const float NetGapSeconds = 0.1f;
    public const float NetRangeBlocks = 96f;

    // --- The insects as shown ---
    public const float ShowRangeBlocks = 72f;
    /// <summary>How big the models are drawn: a locust and a scarab are about this many blocks long.</summary>
    public const float LocustSize = 0.34f;
    public const float ScarabSize = 0.26f;
    /// <summary>How wide a cloud of locusts spreads that is after an arrow, hunting or circling, in blocks.</summary>
    public const float CloudRadius = 0.9f;
    /// <summary>How far behind each other they string out after an arrow.</summary>
    public const float StreamSpacing = 0.22f;
    public const float LocustWingBeatsPerSecond = 17f;
    public const float LocustWingSwing = 1.1f;
    public const float InsectSpeed = 30f;
    public const float InsectPull = 9f;
    /// <summary>How long an insect takes to come (up out of the ground, off the bow) and to go, in seconds.</summary>
    public const float InsectComeSeconds = 0.3f;
    public const float InsectGoSeconds = 0.5f;
    /// <summary>The clots of sand each scarab throws up as it digs itself out, and their size.</summary>
    public const int ScarabSandPuffs = 3;
    public const float ScarabSandSize = 0.35f;

    // --- Their sounds: the clip is played again each time its gap is over, where the swarm is then ---
    public const float BuzzGapSeconds = 1.05f;
    /// <summary>The buzz of a lone locust and what it grows to with a full cloud, as shares of the clip's level.</summary>
    public const float BuzzVolumeLeast = 0.3f;
    public const float BuzzVolumeMost = 0.8f;
    public const int BuzzFullCount = 12;
    public const float ScuttleVolume = 0.3f;
}
