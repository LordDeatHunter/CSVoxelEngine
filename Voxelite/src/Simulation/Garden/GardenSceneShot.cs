using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player.Scenes;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The shot of a finished floor's scene: from the hub, a little to one side of the symbol gate and a step over a body's
/// head, pushing slowly in on it. The line from the gate out to the camera is walked first and the camera stands short of
/// the first block on it, a player's own included; of the two sides (and straight on) the one that sees the gate from
/// farthest wins.
/// </summary>
internal static class GardenSceneShot
{
    private const float WallMargin = 0.4f;
    // The line starts clear of the gate's own cells
    private const float StartBlocks = 1f;
    private static readonly float[] Sides = [1f, -1f, 0f];

    internal static SceneShot Of(GardenSite site, int floor, ChunkManager chunks)
    {
        var gate = site.Layout.SymbolGateOf(floor);
        var (u, v) = gate.ColumnAt(0, 0);
        var (x, z) = site.ToWorld(u, v);
        var (du, dv) = gate.Facing;
        var (backX, backZ) = site.DirectionToWorld(-du, -dv);
        var back = new Vector3(backX, 0f, backZ);
        var across = new Vector3(-backZ, 0f, backX);
        var middle = new Vector3(x + 0.5f, gate.FloorY + 2.5f, z + 0.5f);
        var start = middle + back * StartBlocks;

        var best = Vector3.Zero;
        foreach (var side in Sides)
        {
            var way = back * GardenPlayConfig.SceneBackBlocks + across * (side * GardenPlayConfig.SceneSideBlocks)
                       + Vector3.UnitY * (gate.FloorY + GardenPlayConfig.SceneEyeRows - middle.Y);
            var clear = way * CameraSight.ShareClear(start, way, WallMargin, chunks);
            if (clear.LengthSquared() > best.LengthSquared() + 0.01f) best = clear;
        }
        // The way in is part of the way out, so it is clear too
        var push = MathF.Min(GardenPlayConfig.ScenePushBlocks, best.Length() * 0.4f);
        var to = start + best - best.NormalizeSafeOr(Vector3.Zero, 1e-6f) * push;
        return new SceneShot(start + best, to, middle, GardenPlayConfig.SceneFov,
            GardenPlayConfig.SceneSeconds - SceneConfig.CutSeconds);
    }
}
