namespace VoxelEngine.Magic.Arcana;

/// <summary>What studying a thing does (<see cref="ArcanaStudy.Judge"/>).</summary>
public enum ScanVerdict : byte
{
    /// <summary>A new kind of thing: it counts once toward every aspect it carries.</summary>
    New,

    /// <summary>Already studied: it counts only once.</summary>
    AlreadyScanned,

    /// <summary>It carries no aspect, so there is nothing to learn from it (and it is not recorded).</summary>
    CarriesNothing,
}
