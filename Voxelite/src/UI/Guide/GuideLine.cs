namespace VoxelEngine.UI.Guide;

/// <summary>One line (wrapped by the renderer) of an entry's page; <paramref name="Stat"/> is a bar's, and
/// <paramref name="Food"/> and <paramref name="OtherFood"/> (0 for none) are the items a row of foods pictures.</summary>
public readonly record struct GuideLine(GuideLineKind Kind, string Text, GuideStat Stat = default, ushort Food = 0,
    ushort OtherFood = 0);
