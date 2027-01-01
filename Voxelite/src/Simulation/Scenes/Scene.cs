using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation.Scenes;

/// <summary>One scene that plays (<see cref="SceneStage"/>): its clock, which whoever started it reads to time what happens
/// in it, and who still watches.</summary>
public sealed class Scene
{
    internal Scene(float seconds) => Seconds = seconds;

    /// <summary>How long it plays; the clock goes on to it even when everybody left.</summary>
    public float Seconds { get; }

    /// <summary>Seconds since it began.</summary>
    public float Time { get; internal set; }

    /// <summary>Whether it is over and every viewer is back.</summary>
    public bool IsOver => Time >= Seconds;

    /// <summary>Those who watch it now.</summary>
    public IReadOnlyList<IMobTarget> Viewers => Watchers;

    internal List<IMobTarget> Watchers { get; } = [];
}
