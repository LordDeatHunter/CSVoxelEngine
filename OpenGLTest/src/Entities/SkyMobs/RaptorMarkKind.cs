namespace VoxelEngine.Entities.SkyMobs;

/// <summary>What a <see cref="RaptorMark"/> announces, which fixes its outline. The numbers are the wire's.</summary>
public enum RaptorMarkKind : byte
{
    /// <summary>The strip a committed swoop sweeps along.</summary>
    Swoop = 0,

    /// <summary>The cone a wing gust blows down.</summary>
    Gust = 1,

    /// <summary>The disc a dropped boulder comes down on.</summary>
    Boulder = 2,
}
