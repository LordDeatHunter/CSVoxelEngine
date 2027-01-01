using System;

namespace VoxelEngine.Chunks.Sources;

/// <summary>
/// One structure template stood in a <see cref="TestWorldLayout"/>, so a building can be filmed on open ground without
/// searching a world for it: its file name, the world cell of its lowest north-west corner and its clockwise quarter turns.
/// The name is resolved when a <see cref="TestWorldSource"/> is built, so a layout parses without the content registry.
/// </summary>
public sealed record TestWorldStructure
{
    public TestWorldStructure(string name, (int X, int Y, int Z) origin, int turns)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Origin = origin;
        Turns = turns & 3;
    }

    /// <summary>The template's file name.</summary>
    public string Name { get; }

    /// <summary>The world cell of its lowest north-west corner: its bottom layer, whatever its ground layer.</summary>
    public (int X, int Y, int Z) Origin { get; }

    /// <summary>Its clockwise quarter turns, 0 to 3.</summary>
    public int Turns { get; }
}
