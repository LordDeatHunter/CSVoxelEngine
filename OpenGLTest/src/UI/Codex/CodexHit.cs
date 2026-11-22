namespace VoxelEngine.UI.Codex;

/// <summary>One codex hit-test result: what was hit and, for an aspect or an item, which one.</summary>
public readonly record struct CodexHit(CodexHitKind Kind, int Index = -1);
