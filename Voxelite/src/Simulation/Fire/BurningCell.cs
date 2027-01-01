namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// One cell on fire (<see cref="BlockFireManager"/>): a burning block, or the small flame a strike leaves on the face
/// of a block that does not burn (<see cref="IsSpark"/>). State beside the block, never in its state byte.
/// </summary>
public sealed class BurningCell
{
    /// <summary><see cref="Face"/> of a burning block: the whole block burns, no one face.</summary>
    public const byte NoFace = 255;

    /// <summary>The block that caught fire; a cell holding anything else is no longer burning. 0 for a spark, and for
    /// a restored cell until its first tick reads the block.</summary>
    public ushort Id;

    /// <summary>Seconds it has burned.</summary>
    public float Elapsed;

    /// <summary>Seconds it burns in all before the block is gone (a spark: before it goes out).</summary>
    public float Duration;

    /// <summary>How many more times the fire may hand itself on from here (<see cref="FireConfig.StartVigor"/>).</summary>
    public byte Vigor;

    /// <summary>Whether a spell or a burning body lit it: such a fire takes only kindling, never worked wood.</summary>
    public bool Tame;

    /// <summary>The struck face a spark sits on (an index into <c>Chunk.CubeFaces</c>), or <see cref="NoFace"/>.</summary>
    public byte Face = NoFace;

    /// <summary>Whether this is a strike's small flame on a block that does not burn.</summary>
    public bool IsSpark => Face != NoFace;

    /// <summary>How far through its burn it is, 0..1: what chars the block as it is drawn.</summary>
    public float Progress => Duration > 0f ? System.Math.Clamp(Elapsed / Duration, 0f, 1f) : 1f;
}
