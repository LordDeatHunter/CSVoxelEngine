namespace VoxelEngine.Simulation.Signs;

/// <summary>What one sign says: its cleaned lines (<see cref="SignText.Clean"/>), top first, and how they line up.</summary>
public sealed record SignWriting(string[] Lines, SignAlign Align);
