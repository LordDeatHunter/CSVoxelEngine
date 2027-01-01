namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the ground a body sinks into (<c>src/Mires/</c>: quicksand, deep mud). What differs from block to block (how
/// fast each sinks a body, how deep it drags a calm one) is the block's own data (<c>mire</c>); this is what they share.
/// </summary>
public static class MireConfig
{
    /// <summary>The most of a body's height a mire drags under while it does not struggle, whatever the block's own depth
    /// says, so a calm body's head always stays out.</summary>
    public const float CalmBodyShare = 0.62f;
    /// <summary>How fast a body that pushes slowly against solid ground works its way up it, in blocks a second.</summary>
    public const float ClimbSpeed = 0.65f;
    /// <summary>How deep the feet still are where that climb ends: within an ordinary step of the bank's top.</summary>
    public const float ClimbTopDepth = 0.3f;
    /// <summary>The deepest the feet may be for a jump to start at all.</summary>
    public const float JumpDepth = 0.35f;
    /// <summary>How fast a fall into a mire is taken up, per second, and the most of its speed that gets past the surface:
    /// a jump in goes about to the waist.</summary>
    public const float DragRate = 10f;
    public const float EntrySpeed = 12f;
    /// <summary>How fast a dropped item goes under, in blocks a second.</summary>
    public const float DropSinkSpeed = 0.12f;

    // --- What is seen and heard of it (MireEffects) ---
    /// <summary>Blocks a body moves inside a mire, any way, between two sucking sounds.</summary>
    public const float StirBlocks = 0.9f;
    /// <summary>Clods a body going in throws up, and one working its way on.</summary>
    public const int EntryClods = 8;
    public const int StirClods = 2;
    /// <summary>How far from the eye bodies are watched for it, in blocks.</summary>
    public const float EffectRange = 24f;

    // --- The slow bubbles of a mire that has them (MireBubbles) ---
    /// <summary>Random columns looked at each second, how far to each side of the eye and how far down.</summary>
    public const float BubbleLooksPerSecond = 26f;
    public const float BubbleRange = 14f;
    public const int BubbleDepth = 14;
    public const float BubbleVolume = 0.12f;
    public const float BubblePitch = 0.7f;
}
