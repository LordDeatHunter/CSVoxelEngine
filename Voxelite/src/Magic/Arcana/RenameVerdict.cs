namespace VoxelEngine.Magic.Arcana;

/// <summary>What renaming a discovered spell did (<see cref="ArcanaStudy.Rename"/>).</summary>
public enum RenameVerdict : byte
{
    /// <summary>The spell has the new name.</summary>
    Renamed,

    /// <summary>A blank name: the spell is back to its generated one.</summary>
    Cleared,

    /// <summary>The spell has not been discovered (cast) yet.</summary>
    NotDiscovered,

    /// <summary>The name is longer than <see cref="ArcanaConfig.MaxSpellNameLength"/> or holds a control character.</summary>
    Invalid,
}
