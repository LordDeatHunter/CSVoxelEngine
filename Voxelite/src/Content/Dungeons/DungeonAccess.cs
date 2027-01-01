namespace VoxelEngine.Content.Dungeons;

/// <summary>How a dungeon is reached from the surface: a rope shaft under an entrance building
/// (<see cref="ShaftAccess"/>) or a tunnel out to a slope (<see cref="AditAccess"/>).</summary>
public abstract record DungeonAccess
{
    /// <summary>The farthest its cells reach past the layout's extent.</summary>
    public abstract int Reach { get; }
}
