namespace VoxelEngine.UI.Steps;

/// <summary>One thing a step takes: how many, and whether the player is past getting it.</summary>
public readonly record struct StepPart(int Node, int Count, bool Done);
