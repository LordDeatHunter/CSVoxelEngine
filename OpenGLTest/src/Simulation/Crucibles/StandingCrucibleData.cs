using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Crucibles;

/// <summary>One crucible or bucket standing on the ground in its save and wire shape: its cell, the item's content
/// name and what it holds by the ml (by material name, never id; null for a bucket, whose item says what is in it).</summary>
public sealed class StandingCrucibleData
{
    public int[]? Cell { get; set; }
    public string? Item { get; set; }
    public PlayerSaveData.CrucibleData? Contents { get; set; }
}
