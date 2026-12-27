namespace VoxelEngine.Content.Blocks;

/// <summary>
/// How a staged block ages by itself on a timer (its JSON <c>aging</c>, <see cref="BlockType.Aging"/>) once a
/// <c>stageWork</c> has taken it out of its first stage: a salted cheese. The stages after the first share the time
/// evenly, and past the last one the block turns into another. <see cref="Simulation.Aging.AgingManager"/> runs it.
/// </summary>
/// <param name="Seconds">Seconds from the second stage's start until it is done.</param>
/// <param name="BecomesId">The block it turns into.</param>
public sealed record AgingProfile(float Seconds, ushort BecomesId)
{
    /// <summary>The stage a block of <paramref name="stageCount"/> stages is in after <paramref name="seconds"/>.</summary>
    public byte StageAt(float seconds, int stageCount) =>
        (byte)System.Math.Clamp(1 + (int)(seconds / Seconds * (stageCount - 1)), 1, stageCount - 1);

    /// <summary>The seconds at which a block of <paramref name="stageCount"/> stages enters <paramref name="stage"/>.</summary>
    public float StartOf(byte stage, int stageCount) => Seconds * (stage - 1) / (stageCount - 1);
}
