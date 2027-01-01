namespace VoxelEngine.Config;

/// <summary>Tuning of the pieces a broken block falls apart into (<c>Particles/Crumble</c>).</summary>
public static class CrumbleConfig
{
    /// <summary>Pieces a whole cube breaks into; a smaller shape breaks into fewer, by its volume.</summary>
    public const int PiecesPerCube = 14;
    /// <summary>The most pieces one break makes, however many boxes its shape has.</summary>
    public const int MaxPiecesPerBreak = 20;
    /// <summary>The fewest a break makes of a shape that can still be cut.</summary>
    public const int MinPiecesPerBreak = 4;
    /// <summary>A piece longer than this, in blocks, is cut again whatever the count, so a post falls in lengths.</summary>
    public const float MaxPieceEdge = 0.6f;
    /// <summary>No cut leaves a piece thinner than this along the cut.</summary>
    public const float MinPieceEdge = 0.1875f;
    /// <summary>Where along a piece it is cut: from this share to one less it, so the pieces come out uneven.</summary>
    public const float CutShareMin = 0.36f;
    /// <summary>Cuts land on this grid (texels of a 16-pixel tile), so no pixel of the texture is split.</summary>
    public const float CutGridPerBlock = 16f;
    /// <summary>How bright a fresh cut face is beside the block's skin.</summary>
    public const float CutFaceShade = 0.86f;

    /// <summary>Pieces alive at once, over every break; a new break pushes the oldest out.</summary>
    public const int MaxLivePieces = 320;
    /// <summary>Breaks in one frame that still get all their pieces; more share them out.</summary>
    public const int FullBreaksPerFrame = 4;
    /// <summary>Pieces of a whole blast, however many blocks it takes.</summary>
    public const int BlastPieces = 180;
    /// <summary>Pieces of each block of a blast that is shown breaking.</summary>
    public const int BlastPiecesPerBlock = 4;
    /// <summary>A break farther from the eye than this shows nothing.</summary>
    public const float RangeBlocks = 64f;

    /// <summary>Seconds a piece lives, and the share of that each piece's own life strays by.</summary>
    public const float LifeSeconds = 1f;
    public const float LifeJitter = 0.15f;
    /// <summary>The end of its life a piece spends shrinking away.</summary>
    public const float ShrinkSeconds = 0.18f;

    /// <summary>Launch: away from whoever broke the block, outward from the block's middle (per block of distance),
    /// and up, in blocks per second.</summary>
    public const float PushSpeed = 1.7f;
    public const float SpreadPerBlock = 3.6f;
    public const float LiftSpeed = 1.6f;
    /// <summary>The speed a block dug out of the ground bursts at toward its open side: all of it with one side open,
    /// none with half of them.</summary>
    public const float VentSpeed = 3.6f;
    /// <summary>The random part of a launch, in blocks per second on each axis.</summary>
    public const float ScatterSpeed = 0.5f;
    /// <summary>The fastest random spin about each axis, in radians per second.</summary>
    public const float SpinSpeed = 5f;
    /// <summary>The speed a blast throws the pieces beside its center at, how far that is tipped up, and how many times
    /// the blast's radius away it would have died down to nothing, so the blocks of its rim are flung too.</summary>
    public const float BlastSpeed = 14f;
    public const float BlastReach = 1.8f;
    public const float BlastUpBias = 0.6f;

    /// <summary>Physics: the longest step, the share of an impact that bounces back, the slowest impact that bounces, and
    /// the friction of a piece on the ground.</summary>
    public const float StepSeconds = 1f / 120f;
    public const float Restitution = 0.28f;
    public const float BounceMinSpeed = 1.4f;
    public const float Friction = 0.6f;
    /// <summary>How fast the ground takes the spin out of a piece touching it, per second.</summary>
    public const float GroundSpinDrag = 3f;
}
