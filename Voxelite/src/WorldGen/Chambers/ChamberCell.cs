namespace VoxelEngine.WorldGen.Chambers;

/// <summary>What the chamber caves make of one cell.</summary>
internal enum ChamberCell : byte
{
    /// <summary>Left as it was: the chambers neither open nor keep it.</summary>
    Rock,
    /// <summary>Opened: chamber or passage air.</summary>
    Open,
    /// <summary>Kept: a landform's rock inside a chamber, which no other carver may clear.</summary>
    Kept,
}
