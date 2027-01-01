using System;
using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.Player.Scenes;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The scene of a finished floor, on the authoritative side: a beat after its last room is finished every living player
/// inside the garden is taken to watch the symbol gate open, on the world's <see cref="SceneStage"/>. The gate opens at its
/// moment even when everybody skipped; with nobody inside it just opens. Nothing here is saved: a world closed before the
/// gate opened finds the floor finished and the gate shut, and plays the scene when it is next visited. Main thread only.
/// </summary>
public sealed class GardenScenes(SceneStage stage)
{
    private sealed class FloorScene(GardenRecord record, int floor)
    {
        internal GardenRecord Record { get; } = record;
        internal int Floor { get; } = floor;
        internal float Beat { get; set; } = GardenPlayConfig.SceneBeatSeconds;
        internal Scene? Scene { get; set; }
    }

    private readonly List<FloorScene> _scenes = [];

    /// <summary>The camera's shot of a floor's symbol gate (<see cref="GardenSceneShot.Of"/>); unset, gates open without a
    /// scene.</summary>
    internal Func<GardenSite, int, SceneShot>? ShotOf { get; set; }

    /// <summary>Whether a scene is on its way or playing on the garden's floor.</summary>
    public bool IsPlaying(GardenRecord record, int floor) => _scenes.Exists(s => s.Record == record && s.Floor == floor);

    /// <summary>Starts the scenes of the record's floors whose rooms are all finished and whose gate is still shut.</summary>
    internal void Watch(GardenRecord record)
    {
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
        {
            if (!record.Progress.IsFloorFinished(floor) || IsPlaying(record, floor)
                || record.Progress.HasOpened(record.Site.Layout.SymbolGateOf(floor).Index))
                continue;
            _scenes.Add(new FloorScene(record, floor));
        }
    }

    internal void Update(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = _scenes.Count - 1; i >= 0; i--)
        {
            var playing = _scenes[i];
            if (playing.Scene == null)
            {
                playing.Beat -= deltaTime;
                if (playing.Beat > 0f) continue;
                playing.Scene = Begin(playing.Record.Site, playing.Floor, targets);
            }
            if (playing.Scene is not { } scene || scene.Time >= GardenPlayConfig.SceneGateSeconds)
                playing.Record.Progress.TryOpenSymbolGate(playing.Floor);
            if (playing.Scene is not { IsOver: false }) _scenes.RemoveAt(i);
        }
    }

    private Scene? Begin(GardenSite site, int floor, IReadOnlyList<IMobTarget> targets) =>
        ShotOf == null
            ? null
            : stage.Play([ShotOf(site, floor)], targets, target =>
            {
                var (x, y, z) = target.Eye.BlockCell();
                return site.IsIndoors(x, y, z);
            });
}
