namespace VoxelEngine.UI.Guide;

/// <summary>What a point on the guide pages lands on.</summary>
public enum GuideHitKind
{
    None,
    /// <summary>A side tab; the index is its <see cref="GuideSection"/>.</summary>
    Section,
    Search,
    /// <summary>A listed thing; the index is its place in the list.</summary>
    Entry,
    /// <summary>The plan's layer slider; the index is the layer under the point.</summary>
    Slider,
    /// <summary>The plan itself, which a drag turns.</summary>
    Plan,
    /// <summary>The button that shows the structure in the world, or stops it.</summary>
    ShowInWorld,
    /// <summary>The button that turns a structure's page between its plan and its notes.</summary>
    Notes,
}
