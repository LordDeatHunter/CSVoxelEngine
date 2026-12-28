namespace VoxelEngine.WorldGen.Shrines;

/// <summary>What a piece of a shrine's way down is.</summary>
public enum ShrinePart : byte
{
    /// <summary>A straight run three wide, level or stairs.</summary>
    Passage,
    /// <summary>The small square where two runs meet at a corner.</summary>
    Landing,
    /// <summary>The treasure room, shut in between the two doors.</summary>
    Treasure,
    /// <summary>The room of the offering bowls, whose door bars the way on.</summary>
    Puzzle,
    /// <summary>A room of toad tiles and dart masks.</summary>
    Darts,
    /// <summary>A room of flint spikes.</summary>
    Spikes,
    /// <summary>A room the jungle's beasts have moved into.</summary>
    Nest,
}
