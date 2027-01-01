namespace VoxelEngine.UI.Guide;

/// <summary>What a line of an entry's page is, which is how it is drawn.</summary>
public enum GuideLineKind
{
    /// <summary>What the thing is ("Rare Tool", "Hostile creature"), beside its picture.</summary>
    Kind,
    Body,
    Faint,
    /// <summary>A small heading over what follows.</summary>
    Heading,
    /// <summary>One of the equipment's numbers, as a bar.</summary>
    Stat,
    /// <summary>The studied thing's aspects, as a row of icons.</summary>
    Aspects,
    /// <summary>A row of up to two of a creature's foods, each its icon and name.</summary>
    Foods,
}
