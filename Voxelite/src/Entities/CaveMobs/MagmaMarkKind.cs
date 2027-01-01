namespace VoxelEngine.Entities.CaveMobs;

/// <summary>What a <see cref="MagmaMark"/> announces; it names the mark's outline, its tint and its burst.</summary>
public enum MagmaMarkKind : byte
{
    /// <summary>A ring on the lava where the body will surface.</summary>
    Surfacing,

    /// <summary>A disc under a one-armed slam.</summary>
    Slam,

    /// <summary>A disc under the two-fisted crush.</summary>
    Crush,

    /// <summary>A disc under the two-fisted smash.</summary>
    Smash,

    /// <summary>The cone an arm sweeps.</summary>
    Sweep,

    /// <summary>The shadow of a falling boulder.</summary>
    Boulder,

    /// <summary>One segment of an arm a surge runs down.</summary>
    Surge,

    /// <summary>One sector of the ring about to erupt.</summary>
    Eruption,

    /// <summary>Where a lobbed bomb comes down.</summary>
    Bomb,

    /// <summary>The line a lance of magma is about to run along.</summary>
    Lance,

    /// <summary>A disc a geyser is about to burst through.</summary>
    Geyser,
}
