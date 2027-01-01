using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Swimming;

/// <summary>
/// The GL-free lily pad rules, shared by singleplayer, the server and the physics (a block that sets
/// <see cref="BlockType.SwimBreaks"/>): a pad is a thin floor on the water (it collides by its hitbox, see
/// <see cref="BodyCollision.BodyCollides"/>), except to a body whose feet are <see cref="LilyPadConfig.SwimThroughDepth"/>
/// under its bottom face, which swims through it, and a body that falls on it hard, which <see cref="Plunge"/> puts there.
/// <see cref="CellsToBreak"/> says which pads such a swimmer breaks
/// and <see cref="ClimbOnto"/> lifts a gently surfacing one onto a pad it is stuck under.
/// </summary>
internal static class LilyPads
{
    /// <summary>Whether a body with its feet at <paramref name="feetY"/> passes through the pad <paramref name="id"/>
    /// whose cell is at <paramref name="cellY"/> (any other block: false).</summary>
    internal static bool SwimsThrough(ushort id, float feetY, int cellY) =>
        BlockType.ById[id] is { SwimBreaks: true } && feetY < cellY - LilyPadConfig.SwimThroughDepth;

    /// <summary>
    /// The pad cells a swimming body breaks this state. The body, at eye <paramref name="eye"/> having come from
    /// <paramref name="previousEye"/>, must be <paramref name="swimming"/> and overlap the pad; a body standing on top
    /// (feet at the pad's top) never does. The one rule that decides climbing against breaking: a body that is
    /// <b>rising</b> (gaining <see cref="LilyPadConfig.RiseEpsilon"/> or more) without <paramref name="sprinting"/> is
    /// surfacing gently and spares the pad; swimming level or down into it, or surfacing with sprint, breaks it. A body that
    /// came down breaks the pads anywhere on its way, however far it fell since the last state.
    /// </summary>
    internal static void CellsToBreak(ChunkManager chunks, Vector3 previousEye, Vector3 eye, bool swimming, bool sprinting,
        List<(int X, int Y, int Z)> cells)
    {
        if (!swimming) return;
        if (!sprinting && eye.Y - previousEye.Y > LilyPadConfig.RiseEpsilon) return;
        Overlapping(chunks, eye, cells, Math.Clamp(previousEye.Y - eye.Y, 0f, LilyPadConfig.PlungeSweepBlocks));
    }

    /// <summary>
    /// Where a body (eye <paramref name="eye"/>) that a pad has just stopped falling at <paramref name="fallSpeed"/> goes on:
    /// in the water under the pad, whose cell <see cref="CellsToBreak"/> then takes. Null when it came down gently, no pad is
    /// under its feet, or something else (the bank it half stands on, a pad laid on the ground) holds it up.
    /// </summary>
    internal static Vector3? Plunge(ChunkManager chunks, Vector3 eye, float fallSpeed)
    {
        if (fallSpeed < LilyPadConfig.PlungeMinSpeed) return null;
        var cells = new List<(int X, int Y, int Z)>(4);
        Overlapping(chunks, eye with { Y = eye.Y - BoxSweep.StepSize }, cells);
        if (cells.Count == 0) return null;
        var lowest = int.MaxValue;
        foreach (var (_, y, _) in cells) lowest = Math.Min(lowest, y);
        var under = eye with { Y = lowest - LilyPadConfig.SwimThroughDepth - 0.001f + Camera.EyeHeight };
        return under.Y >= eye.Y || BodyCollision.BodyCollides(under, chunks) || !PlayerBodyProbe.InWater(under, chunks) ? null : under;
    }

    /// <summary>
    /// The position that lifts a body (eye <paramref name="eye"/>) that is stuck under or around a pad onto its top
    /// (the feet a hair above it), or null when no pad overlaps the body or the lifted body would not fit.
    /// </summary>
    internal static Vector3? ClimbOnto(ChunkManager chunks, Vector3 eye)
    {
        var cells = new List<(int X, int Y, int Z)>(2);
        Overlapping(chunks, eye, cells);
        if (cells.Count == 0) return null;
        var top = float.MinValue;
        foreach (var (x, y, z) in cells)
            top = MathF.Max(top, y + BlockType.ById[chunks.GetBlockGlobal(x, y, z)]!.Hitboxes[0].Max.Y);
        var lifted = eye with { Y = top + 0.001f + Camera.EyeHeight };
        return BodyCollision.BodyCollides(lifted, chunks) ? null : lifted;
    }

    // The pad cells whose slab the body box overlaps, the box drawn up by what it came down
    private static void Overlapping(ChunkManager chunks, Vector3 eye, List<(int X, int Y, int Z)> cells, float descent = 0f)
    {
        var feetY = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feetY, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feetY + PlayerPhysics.PlayerHeight + descent,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var type = BlockType.ById[chunks.GetBlockGlobal(x, y, z)];
            if (type is not { SwimBreaks: true }) continue;
            var box = type.Hitboxes[0];
            if (feetY < y + box.Max.Y && max.Y > y + box.Min.Y)
                cells.Add((x, y, z));
        }
    }
}
