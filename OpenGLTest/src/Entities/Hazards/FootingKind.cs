namespace VoxelEngine.Entities.Hazards;

/// <summary>What a walker finds in one column beside it.</summary>
public enum FootingKind
{
    /// <summary>Ground it can step onto, water it can wade or swim into, or lava that does nothing to it.</summary>
    Open,

    /// <summary>Too high to step onto.</summary>
    Wall,

    /// <summary>A drop a mob does not take, or cells that are not loaded.</summary>
    Drop,

    /// <summary>A cell that hurts it.</summary>
    Harmful,
}
