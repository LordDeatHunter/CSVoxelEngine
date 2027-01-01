namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>What part of a <see cref="DesertHollow"/> a column is to what grows there.</summary>
public enum HollowGround : byte
{
    /// <summary>None: the plain with its own plants.</summary>
    None,

    /// <summary>Rock, a wall's foot, the way out or a cleft's edge: nothing grows.</summary>
    Bare,

    /// <summary>The open floor of the basin.</summary>
    Basin,

    /// <summary>The floor of a room in a cleft.</summary>
    Cleft,
}
