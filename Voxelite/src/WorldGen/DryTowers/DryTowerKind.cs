namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>The outline of one dry tower's crown (<see cref="DryTowerCrown"/>).</summary>
internal enum DryTowerKind : byte
{
    /// <summary>A broad, broken, nearly level top with one tooth standing on it.</summary>
    Flat,

    /// <summary>One long slanting plane rising to a sharp edge that drops sheer on its far side.</summary>
    Blade,

    /// <summary>A shoulder that rounds off on every side.</summary>
    Rounded,

    /// <summary>Two or three great steps from one end to the other.</summary>
    Stepped,

    /// <summary>Two horns with a notch between them.</summary>
    Horned,
}
