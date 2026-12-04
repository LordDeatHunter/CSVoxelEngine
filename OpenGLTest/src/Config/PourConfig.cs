namespace VoxelEngine.Config;

/// <summary>
/// How a crucible's pour into a mold reads on the body (<c>Player/Posing/PourPose</c>): the crucible is brought down
/// toward the mold, then tipped over its lip, and the molten stream runs from the lip into the mold. The authoritative
/// pour itself (its rate, its hold) is <c>Simulation/CastingManager</c>'s.
/// </summary>
public static class PourConfig
{
    /// <summary>Seconds the whole lowering and tipping takes; letting go plays it back the other way.</summary>
    public const float LowerSeconds = 0.75f;

    /// <summary>The share of the pour's progress the crucible spends coming down before it starts to tip.</summary>
    public const float TipStart = 0.45f;

    /// <summary>Degrees the bowl is tipped over its lip at full pour: past level, so the metal leaves the lip.</summary>
    public const float TipDegrees = 100f;

    /// <summary>The share of the tip at which the metal reaches the lip and the stream starts to run.</summary>
    public const float StreamStart = 0.6f;

    /// <summary>Blocks above the mold's top the lowered hand aims for: the crucible is held just over the mold, as low
    /// as the arm reaches toward it.</summary>
    public const float HoldHeight = 0.45f;

    /// <summary>The share of the arm's full length the hand reaches out toward the mold, short of locking the elbow.</summary>
    public const float ReachShare = 0.9f;

    /// <summary>The body bowing into the pour at full weight, radians: the torso leans forward, the hips and knees
    /// bend, and the whole body sinks by <see cref="BodyDrop"/> blocks.</summary>
    public const float TorsoLean = 0.3f;
    public const float HipBend = 0.22f;
    public const float KneeBend = 0.4f;
    public const float BodyDrop = 0.07f;

    /// <summary>The elbow's pole in the torso's frame (x right, y up, z back): out to the side and down, so the arm
    /// reaches out under the crucible rather than folding up.</summary>
    public static readonly System.Numerics.Vector3 ElbowPole = new(0.8f, -0.6f, 0.2f);

    /// <summary>Width of the molten stream, in blocks.</summary>
    public const float StreamWidth = 1.5f / 16f;

    /// <summary>How many straight pieces the stream's falling arc is drawn as.</summary>
    public const int StreamSegments = 8;

    /// <summary>How far the stream sways side to side mid-fall, in blocks, and how fast, in cycles per second.</summary>
    public const float StreamWobble = 0.012f;
    public const float StreamWobbleHz = 3f;
}
