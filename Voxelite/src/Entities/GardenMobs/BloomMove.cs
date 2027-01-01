namespace VoxelEngine.Entities.GardenMobs;

/// <summary>A move of the <see cref="OldBloom"/>: the variant its attack count names, each one clip.</summary>
public enum BloomMove : byte
{
    /// <summary>It lifts out of its sleep: the entrance.</summary>
    Rise,

    /// <summary>It heaves a root up through the floor.</summary>
    Whip,

    /// <summary>It twists, dragging the vine round.</summary>
    Sweep,

    /// <summary>It rises and drops, shaking the hall.</summary>
    Quake,

    /// <summary>It spits thorn seeds from its crown.</summary>
    Seeds,

    /// <summary>It strains, and lines of roots run out from it.</summary>
    Spokes,

    /// <summary>Its petals peel off its hearts, slowly.</summary>
    Peel,

    /// <summary>They snap shut again.</summary>
    Close,

    /// <summary>A heart died: it shrieks and covers the others at once.</summary>
    Shriek,
}
