namespace VoxelEngine.UI.Guide;

/// <summary>One line (wrapped by the renderer) of an entry's page; <paramref name="Stat"/> is a bar's.</summary>
public readonly record struct GuideLine(GuideLineKind Kind, string Text, GuideStat Stat = default);
