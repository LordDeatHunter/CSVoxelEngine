using System;
using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The scene of a finished floor, on the authoritative side: a beat after its last room is finished every living player
/// inside the garden is taken to watch the symbol gate open (<see cref="IMobTarget.InScene"/>, which spares them all harm
/// and every shove), and a few seconds later all of them are back, by the clock alone. A player who skips, dies or leaves
/// is back on their own and changes nothing for the others. With nobody inside the gate just opens. Nothing here is saved: a
/// world closed before the gate opened finds the floor finished and the gate shut, and plays the scene when it is next
/// visited. Main thread only.
/// </summary>
public sealed class GardenScenes
{
    private sealed class Scene(GardenRecord record, int floor)
    {
        internal GardenRecord Record { get; } = record;
        internal int Floor { get; } = floor;
        // Seconds since it began, below zero while its beat runs
        internal float Time { get; set; } = -GardenPlayConfig.SceneBeatSeconds;
        internal List<IMobTarget> Viewers { get; } = [];
    }

    private readonly List<Scene> _scenes = [];

    /// <summary>Raised when a player starts to watch a scene (true) and when they are back (false), with the garden and the
    /// floor. The one side that shows it to that player listens.</summary>
    public event Action<IMobTarget, GardenRecord, int, bool>? Watching;

    /// <summary>Whether a scene is on its way or playing on the garden's floor.</summary>
    public bool IsPlaying(GardenRecord record, int floor) => _scenes.Exists(s => s.Record == record && s.Floor == floor);

    /// <summary>Takes <paramref name="target"/> out of the scene they are watching; nothing when they are in none.</summary>
    public void Skip(IMobTarget target)
    {
        foreach (var scene in _scenes)
            if (scene.Viewers.Remove(target)) Release(scene, target);
    }

    /// <summary>Starts the scenes of the record's floors whose rooms are all finished and whose gate is still shut.</summary>
    internal void Watch(GardenRecord record)
    {
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
        {
            if (!record.Progress.IsFloorFinished(floor) || IsPlaying(record, floor)
                || record.Progress.HasOpened(record.Site.Layout.SymbolGateOf(floor).Index))
                continue;
            _scenes.Add(new Scene(record, floor));
        }
    }

    internal void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = _scenes.Count - 1; i >= 0; i--)
        {
            var scene = _scenes[i];
            var before = scene.Time;
            scene.Time += deltaTime;
            if (scene.Time < 0f) continue;
            if (before < 0f)
            {
                Gather(scene, targets);
                if (scene.Viewers.Count == 0)
                {
                    scene.Record.Progress.TryOpenSymbolGate(scene.Floor);
                    _scenes.RemoveAt(i);
                    continue;
                }
            }

            if (scene.Time >= GardenPlayConfig.SceneGateSeconds) scene.Record.Progress.TryOpenSymbolGate(scene.Floor);
            var over = scene.Time >= GardenPlayConfig.SceneSeconds;
            for (var v = scene.Viewers.Count - 1; v >= 0; v--)
            {
                var viewer = scene.Viewers[v];
                if (!over && !viewer.IsDead && IsPresent(viewer, targets)) continue;
                scene.Viewers.RemoveAt(v);
                Release(scene, viewer);
            }
            // The gate opens at its moment even when everybody skipped
            if (over) _scenes.RemoveAt(i);
        }
    }

    private void Gather(Scene scene, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var (x, y, z) = target.Eye.BlockCell();
            if (target.IsDead || target.InScene || !scene.Record.Site.IsIndoors(x, y, z)) continue;
            target.InScene = true;
            scene.Viewers.Add(target);
            Watching?.Invoke(target, scene.Record, scene.Floor, true);
        }
    }

    private void Release(Scene scene, IMobTarget viewer)
    {
        viewer.InScene = false;
        Watching?.Invoke(viewer, scene.Record, scene.Floor, false);
    }

    private static bool IsPresent(IMobTarget viewer, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
            if (ReferenceEquals(targets[i], viewer)) return true;
        return false;
    }
}
