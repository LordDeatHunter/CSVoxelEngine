using VoxelEngine.Player;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.UI.Dungeons;

namespace VoxelEngine.Effects.Dungeons;

/// <summary>The dungeon strip of the local player and what feeds it: the world's own <see cref="DungeonReadouts"/> where it
/// is authoritative, the server's messages (<see cref="Mirror"/>) on a client. Never built on a headless server. Main
/// thread only.</summary>
internal sealed class DungeonHud(Camera camera, DungeonReadouts? readouts)
{
    private DungeonReadout? _readout;
    private float _wait;

    internal DungeonStrip Strip { get; } = new();

    /// <summary>A client's server told what its player's dungeon is like now, null for none.</summary>
    internal void Mirror(DungeonReadout? readout) => _readout = readout;

    internal void Update(float deltaTime)
    {
        _wait -= deltaTime;
        if (readouts != null && _wait <= 0f)
        {
            _wait = HudConfig.DungeonReadSeconds;
            _readout = readouts.Read(camera.Position, _readout);
        }
        Strip.Update(deltaTime, _readout);
    }
}
