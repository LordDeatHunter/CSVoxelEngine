namespace VoxelEngine.Entities.SkyMobs;

/// <summary>Which attack a <see cref="RaptorMark"/> belongs to, which fixes its outline.</summary>
public enum RaptorMarkKind : byte
{
    /// <summary>The cone a wing gust blows down.</summary>
    Gust,

    /// <summary>The disc a dropped boulder comes down on.</summary>
    Boulder,
}
