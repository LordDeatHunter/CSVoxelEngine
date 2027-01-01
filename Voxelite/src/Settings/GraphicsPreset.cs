namespace VoxelEngine.Settings;

/// <summary>A named full set of graphics options (<see cref="GraphicsPresets"/>), cheapest first: the order is the
/// strength order the hardware classification (<see cref="PresetRecommender"/>) compares by.</summary>
public enum GraphicsPreset
{
    Low,
    Medium,
    High,
    Ultra,
}
