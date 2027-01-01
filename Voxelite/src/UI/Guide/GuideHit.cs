namespace VoxelEngine.UI.Guide;

/// <summary>A hit on the guide pages: what it is and, for one of several, which one.</summary>
public readonly record struct GuideHit(GuideHitKind Kind, int Index = 0);
