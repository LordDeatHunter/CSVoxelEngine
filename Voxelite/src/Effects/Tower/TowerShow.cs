using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>One tower whose end is playing: its dome and the show's clock.</summary>
internal readonly record struct TowerShow(TowerDomeShape Dome, float Seconds);
