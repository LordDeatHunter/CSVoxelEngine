namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>What a <see cref="ShrineFox"/> is about.</summary>
public enum FoxMood : byte
{
    /// <summary>It keeps its distance: it sits facing whoever is in sight of it, or strolls with nobody there.</summary>
    Watching,

    /// <summary>It trots a stage along its trail.</summary>
    Leading,

    /// <summary>Between two stages it looks back and sits until its follower has caught up.</summary>
    Waiting,

    /// <summary>It digs the cache up.</summary>
    Digging,

    /// <summary>It sits by what it dug up.</summary>
    Guarding,

    /// <summary>It trots off, its business done or its trail lost, and vanishes.</summary>
    Leaving,

    /// <summary>It was hurt: it runs, and vanishes.</summary>
    Bolting,

    /// <summary>It leaps and is not there any more.</summary>
    Vanishing,
}
