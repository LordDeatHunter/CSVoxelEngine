using System;
using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.Player.Scenes;

namespace VoxelEngine.Simulation.Scenes;

/// <summary>
/// The scenes of a world, on the authoritative side: <see cref="Play"/> takes players to watch a row of camera shots, and
/// each of them is back when it is over, by the clock alone. A viewer is <see cref="IMobTarget.InScene"/> meanwhile, which
/// spares them all harm and every shove. One who skips (<see cref="Skip"/>), dies or leaves is back on their own and changes
/// nothing for the others. What happens in a scene is its starter's, timed by the <see cref="Scene"/>'s clock. Nothing here
/// is saved. Main thread only.
/// </summary>
public sealed class SceneStage
{
    private readonly List<Scene> _scenes = [];

    /// <summary>Raised when a player starts to watch, with the shots, and when they are back, with none. The one side that
    /// shows it to that player listens.</summary>
    public event Action<IMobTarget, IReadOnlyList<SceneShot>>? Watching;

    /// <summary>Plays <paramref name="shots"/> to every living player of <paramref name="targets"/> that
    /// <paramref name="takes"/> picks and that watches nothing yet; null, with nothing begun, when that is nobody.</summary>
    public Scene? Play(IReadOnlyList<SceneShot> shots, IReadOnlyList<IMobTarget> targets, Predicate<IMobTarget> takes)
    {
        // The cut back runs on past the last shot
        var seconds = SceneConfig.CutSeconds;
        foreach (var shot in shots) seconds += shot.Seconds;
        var scene = new Scene(seconds);
        for (var i = 0; i < targets.Count; i++)
            if (!targets[i].IsDead && !targets[i].InScene && takes(targets[i])) scene.Watchers.Add(targets[i]);
        if (scene.Watchers.Count == 0) return null;

        _scenes.Add(scene);
        foreach (var viewer in scene.Watchers)
        {
            viewer.InScene = true;
            Watching?.Invoke(viewer, shots);
        }
        return scene;
    }

    /// <summary>Takes <paramref name="target"/> out of the scene they are watching; nothing when they are in none.</summary>
    public void Skip(IMobTarget target)
    {
        foreach (var scene in _scenes)
            if (scene.Watchers.Remove(target)) Release(target);
    }

    /// <summary>One frame of every scene; <paramref name="targets"/> are the players still in the world.</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = _scenes.Count - 1; i >= 0; i--)
        {
            var scene = _scenes[i];
            scene.Time += deltaTime;
            for (var v = scene.Watchers.Count - 1; v >= 0; v--)
            {
                var viewer = scene.Watchers[v];
                if (!scene.IsOver && !viewer.IsDead && IsPresent(viewer, targets)) continue;
                scene.Watchers.RemoveAt(v);
                Release(viewer);
            }
            if (scene.IsOver) _scenes.RemoveAt(i);
        }
    }

    private void Release(IMobTarget viewer)
    {
        viewer.InScene = false;
        Watching?.Invoke(viewer, []);
    }

    private static bool IsPresent(IMobTarget viewer, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
            if (ReferenceEquals(targets[i], viewer)) return true;
        return false;
    }
}
