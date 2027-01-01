namespace VoxelEngine.Config;

/// <summary>The training dummy: its body, how it counts a bout, how it wobbles and how its sign is written
/// (<see cref="Entities.Dummies.TrainingDummy"/>).</summary>
public static class DummyConfig
{
    /// <summary>The body a blow can land on, in blocks: straw head to the foot of the post, and half its width.</summary>
    public const float Height = 1.9f;
    public const float HalfWidth = 0.36f;

    /// <summary>The most dummies one world takes; every one of them is sent to every client.</summary>
    public const int MaxPlaced = 128;

    /// <summary>Blocks from which a dummy is taken back.</summary>
    public const float TakeReachBlocks = 5f;

    /// <summary>Seconds without a hit that end a bout: the sign keeps its number, and the next hit starts counting
    /// afresh.</summary>
    public const float BoutGapSeconds = 5f;

    /// <summary>The shortest time a bout's damage is spread over, so a first blow or a burst reads as itself and never as
    /// a rate of thousands.</summary>
    public const float MinBoutSeconds = 1f;

    /// <summary>Hits closer together than this are one blow (a spray of fragments), which counts one swing of time.</summary>
    public const float SameBlowSeconds = 0.1f;

    /// <summary>The wobble on its post: the spring, the lean a push starts it at in radians a second per block a second,
    /// the most a pile of blows gives it, and how far it ever leans, in radians.</summary>
    public const float SwayHertz = 1.7f;
    public const float SwayDamping = 0.16f;
    public const float SwayPerShove = 0.34f;
    public const float SwayMaxRate = 2.8f;
    public const float SwayMaxLean = 0.3f;

    /// <summary>The push, in blocks a second, a hit with no direction (a status effect's tick) rocks it with, and the
    /// strongest one the wire can carry.</summary>
    public const float TickShove = 1f;
    public const float NetShoveMax = 16f;

    /// <summary>Blocks from the eye at which the sign's number is gone, the stretch it fades over, and the most signs
    /// drawn at once (the nearest win).</summary>
    public const float SignRangeBlocks = 40f;
    public const float SignFadeBlocks = 8f;
    public const int DrawnSigns = 32;

    /// <summary>Capital heights of the number and of the caption under it, in blocks, and the width both must fit.</summary>
    public const float NumberCapHeight = 0.17f;
    public const float CaptionCapHeight = 0.07f;
    public const float SignTextWidth = 0.56f;

    /// <summary>How far the number stands above the board's middle and the caption below it, and how far both float off
    /// the board.</summary>
    public const float NumberRise = 0.045f;
    public const float CaptionDrop = 0.115f;
    public const float SignTextLift = 0.008f;
}
