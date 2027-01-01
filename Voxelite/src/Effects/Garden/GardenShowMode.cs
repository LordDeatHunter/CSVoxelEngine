namespace VoxelEngine.Effects.Garden;

/// <summary>What the cells of a <see cref="GardenGateShow"/> do.</summary>
internal enum GardenShowMode
{
    /// <summary>The heart gives way and the leaves wither: a gate opens.</summary>
    Opening,
    /// <summary>They shake and stay: a gate that will not open.</summary>
    Rattling,
    /// <summary>They grow into the doorway: a fight's vines.</summary>
    Growing,
    /// <summary>They wither at once: the vines of a fight that is over.</summary>
    Falling,
}
