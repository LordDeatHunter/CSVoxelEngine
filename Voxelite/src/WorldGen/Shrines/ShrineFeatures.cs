using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>The working parts of one shrine, as its simulation asks for them (<c>Simulation/Shrines</c>).</summary>
public sealed class ShrineFeatures
{
    /// <summary>The offering bowls in their order round, and the number each one's tablet asks.</summary>
    public List<(int X, int Y, int Z)> Bowls { get; } = [];

    /// <inheritdoc cref="Bowls"/>
    public byte[] Wanted { get; internal set; } = [];

    /// <summary>The cells of the two doors, the lower one's first.</summary>
    public List<(int X, int Y, int Z)> DoorCells { get; } = [];

    /// <summary>The one of the lower door's cells that holds the bolt it can be forced by from below.</summary>
    public (int X, int Y, int Z) Bolt { get; internal set; }

    /// <summary>The dart masks and the level direction each spits in.</summary>
    public List<ShrineMask> Masks { get; } = [];

    /// <summary>Where the beasts of the nests wait.</summary>
    public List<ShrineLair> Lairs { get; } = [];

    /// <summary>The waystone's lower cell.</summary>
    public (int X, int Y, int Z) Waystone { get; internal set; }

    /// <summary>The treasure chest's cell.</summary>
    public (int X, int Y, int Z) Treasure { get; internal set; }
}
