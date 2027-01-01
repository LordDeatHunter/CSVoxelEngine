using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Particles;

namespace VoxelEngine.Simulation.Tapping;

/// <summary>
/// The latex a running tap drips, as every screen shows it: a milky drop falls from the extractor's spout under the
/// hole every <see cref="TappingConfig.DripSeconds"/> and a soft drip sounds now and then, for the local player's tap
/// and every other player's the server lists. Cosmetic only, so a client spawns its own from what it mirrors and a
/// server spawns nothing. Main thread only.
/// </summary>
internal sealed class TapDrips
{
    private readonly Dictionary<(int X, int Y, int Z, int Face), (float Drip, float Sound)> _clocks = new();
    private readonly List<(int X, int Y, int Z, int Face)> _running = [];
    private readonly List<(int X, int Y, int Z, int Face)> _ended = [];

    /// <summary>
    /// The tap hole the local player's extractor drains right now: in singleplayer the tap the world runs for it, on a
    /// connected client the hole its held click started on while the aim is still on that cell (the server runs the
    /// real one). Null when it taps nothing.
    /// </summary>
    internal static (int X, int Y, int Z, int Face)? LocalHole(World world)
    {
        if (!world.IsClientMode) return world.Stations.Taps.FlowingHoleOf(null);
        if (world.RightClick.TapHole is not { } hole || !world.LeftClick.HasSelectedBlock) return null;
        return world.LeftClick.SelectedBlockPosition.BlockCell() == (hole.X, hole.Y, hole.Z) ? hole : null;
    }

    /// <summary>Drips from every running tap this screen knows of: the local player's and every listed other player's.</summary>
    internal void Update(float deltaTime, World world)
    {
        _running.Clear();
        if (LocalHole(world) is { } local) _running.Add(local);
        foreach (var remote in world.Others.Players)
            if (remote.TapHole is { } hole && !_running.Contains(hole))
                _running.Add(hole);
        Drip(deltaTime, world.GetChunkManager(), world.Particles.Debris, world.Sounds);
    }

    private void Drip(float deltaTime, ChunkManager chunks, BlockDebrisSystem debris, WorldSounds sounds)
    {
        _ended.Clear();
        foreach (var hole in _clocks.Keys)
            if (!_running.Contains(hole))
                _ended.Add(hole);
        foreach (var hole in _ended)
            _clocks.Remove(hole);
        foreach (var hole in _running)
        {
            var wood = BlockType.ById[chunks.GetBlockGlobal(hole.X, hole.Y, hole.Z)];
            if (wood?.TapHole is not { } tap || ContentRegistry.MoltenMaterialById(tap.MaterialId) is not { } latex) continue;
            var color = new Vector3(latex.Color.R, latex.Color.G, latex.Color.B) / 255f * 0.92f;
            var (drip, sound) = _clocks.GetValueOrDefault(hole, (0f, 0f));
            drip -= deltaTime;
            sound -= deltaTime;
            var spout = SpoutOf(chunks, hole);
            if (drip <= 0f)
            {
                debris.Gore(spout, -Vector3.UnitY, color, 1, 0.4f, 0.035f);
                drip += TappingConfig.DripSeconds;
            }
            if (sound <= 0f)
            {
                sounds.PlayAt(SfxLibrary.PlopGroup, spout, volume: TappingConfig.DripSoundVolume);
                sound += TappingConfig.DripSoundSeconds;
            }
            _clocks[hole] = (drip, sound);
        }
    }

    /// <summary>Where a tap's drops fall from: the extractor's spout, a little out of the bark and under the hole.</summary>
    internal static Vector3 SpoutOf(ChunkManager chunks, (int X, int Y, int Z, int Face) hole)
    {
        var point = TapHoles.HolePoint(hole.X, hole.Y, hole.Z, hole.Face, chunks.GetStateGlobal(hole.X, hole.Y, hole.Z));
        return point + Chunk.CubeFaces[hole.Face].normal * TappingConfig.SpoutOut - new Vector3(0f, TappingConfig.SpoutDrop, 0f);
    }
}
