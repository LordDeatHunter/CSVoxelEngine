namespace VoxelEngine.Saves;

/// <summary>Where one page of the quest book was looking: its pan (the grid point at the canvas center) and its zoom
/// factor.</summary>
public sealed class QuestPageView
{
    public float PanX { get; set; }

    public float PanY { get; set; }

    public float Zoom { get; set; } = 1f;
}
