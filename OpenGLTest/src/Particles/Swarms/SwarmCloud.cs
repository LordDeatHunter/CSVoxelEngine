using System.Collections.Generic;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Particles.Swarms;

/// <summary>The shown insects of one swarm (<see cref="SwarmFlock"/>).</summary>
internal sealed class SwarmCloud(SwarmView view)
{
    /// <summary>The swarm as it was last heard of.</summary>
    internal SwarmView View { get; set; } = view;

    internal List<SwarmInsect> Insects { get; } = [];

    /// <summary>Whether the swarm was still listed this frame.</summary>
    internal bool Listed { get; set; }

    /// <summary>Seconds until its sound plays again.</summary>
    internal float SoundIn { get; set; }
}
