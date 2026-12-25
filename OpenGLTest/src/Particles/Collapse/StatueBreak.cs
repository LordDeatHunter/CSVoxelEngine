using VoxelEngine.Rendering.Actors;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Particles.Collapse;

/// <summary>A garden statue's figure falling to pieces (<see cref="StatueCrumbleEffects"/>).</summary>
/// <param name="look">How it stood as it broke.</param>
internal sealed class StatueBreak(StatueLook look)
{
    /// <summary>How it stood as it broke.</summary>
    internal StatueLook Look { get; } = look;

    /// <summary>Seconds since.</summary>
    internal float Age { get; set; }

    /// <summary>Its pieces by rig part, made by the first pass that draws them (<see cref="StatuePasses"/>).</summary>
    internal BoneFall[]? Pieces { get; set; }
}
