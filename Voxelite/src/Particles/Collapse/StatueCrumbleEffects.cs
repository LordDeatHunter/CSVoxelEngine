using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Juice;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The show of a Lost Garden statue breaking: its figure falls apart (<see cref="Breaks"/>, drawn by
/// <see cref="Rendering.Actors.StatuePasses"/>), chips and dust fly off it and the camera jolts by its distance. Like
/// <see cref="TowerCollapseEffects"/> it hears of a statue's cell turning into rubble from the statues' own writer in
/// singleplayer and from the server's journal on a client, so both play the same show. Never built on a headless server.
/// Main thread only.
/// </summary>
internal sealed class StatueCrumbleEffects(Camera camera, BlockDebrisSystem chips, ChunkManager chunks, GardenStatues statues)
{
    private readonly List<StatueBreak> _breaks = [];

    /// <summary>The figures falling to pieces right now.</summary>
    internal IReadOnlyList<StatueBreak> Breaks => _breaks;

    /// <summary>One cell rewritten from <paramref name="before"/> to <paramref name="after"/>: a statue's that became rubble,
    /// near enough to see, breaks.</summary>
    internal void OnCellChanged(int x, int y, int z, ushort before, ushort after)
    {
        if (after != GardenPalette.StatueRubble || !GardenPalette.IsStatue(before)) return;
        if (!statues.TryFind((x, y, z), out var statue)) return;
        var distance = Vector3.Distance(camera.Position, statue.Middle);
        if (distance > GardenStatueConfig.ShowBlocks) return;
        _breaks.Add(new StatueBreak(StatueLook.Of(statue)));
        chips.Puff(statue.Middle, new Vector3(x, y, z), after, GardenStatueConfig.BreakChips, GardenStatueConfig.BreakChipSpeed,
            GardenStatueConfig.BreakChipSize, columns: chunks.ColumnSource);
        camera.AddShake(ShakeFalloff.Trauma(GardenStatueConfig.BreakShake, GardenStatueConfig.BreakShakeNearBlocks,
            GardenStatueConfig.BreakShakeRangeBlocks, distance));
    }

    internal void Update(float deltaTime)
    {
        foreach (var broken in _breaks) broken.Age += deltaTime;
        _breaks.RemoveAll(static broken => broken.Age >= GardenStatueConfig.PieceSeconds);
    }
}
