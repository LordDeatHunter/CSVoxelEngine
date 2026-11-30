using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The round of a nectar feeder (the hummingbird): it holds a point in the air for
/// <see cref="WildlifeConfig.NectarDwellMinSeconds"/>..<c>Max</c>, then darts to the next: over a flower in bloom
/// (<see cref="BlockType.Nectar"/>) within <see cref="WildlifeConfig.NectarRangeBlocks"/> when there is one (never the
/// one it just left when there is another), else some point near where it is. <see cref="Tick"/> hands out the point
/// to fly to. Authoritative side only; a client just sees the flight. Main thread only.
/// </summary>
public sealed class NectarVisit
{
    private Vector3? _point;
    private (int X, int Y, int Z)? _flower;
    private float _dwell;

    /// <summary>The cell of the flower it hovers at, or null while it hovers at no flower.</summary>
    public (int X, int Y, int Z)? Flower => _flower;

    /// <summary>Where a body at <paramref name="position"/> flies to (and hovers) this frame.</summary>
    public Vector3 Tick(Vector3 position, float deltaTime, ChunkManager chunks)
    {
        _dwell -= deltaTime;
        if (_point is { } held && _dwell > 0f) return held;

        _dwell = MathUtils.Lerp(WildlifeConfig.NectarDwellMinSeconds, WildlifeConfig.NectarDwellMaxSeconds,
            Random.Shared.NextSingle());
        _flower = Next(chunks, position, _flower, Random.Shared);
        var point = _flower is { } cell
            ? new Vector3(cell.X + 0.5f, cell.Y + WildlifeConfig.NectarHoverLiftBlocks, cell.Z + 0.5f)
            : position + new Vector3(Spread(), Spread() * 0.4f, Spread());
        _point = point;
        return point;
    }

    private static float Spread() => (Random.Shared.NextSingle() * 2f - 1f) * WildlifeConfig.NectarIdleDartBlocks;

    /// <summary>
    /// The flower a feeder at <paramref name="from"/> visits next: one of the blocks in bloom within
    /// <see cref="WildlifeConfig.NectarRangeBlocks"/> (and <see cref="WildlifeConfig.NectarRangeUpBlocks"/> up or
    /// down), any of them as likely as another, except <paramref name="last"/> unless it is the only one. Null when
    /// nothing blooms there.
    /// </summary>
    public static (int X, int Y, int Z)? Next(ChunkManager chunks, Vector3 from, (int X, int Y, int Z)? last,
        Random random)
    {
        var range = WildlifeConfig.NectarRangeBlocks;
        var up = WildlifeConfig.NectarRangeUpBlocks;
        var (cx, cy, cz) = from.BlockCell();
        var found = _found ??= [];
        found.Clear();
        for (var y = cy - up; y <= cy + up; y++)
        for (var z = cz - range; z <= cz + range; z++)
        for (var x = cx - range; x <= cx + range; x++)
            if (chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.ById[id] is { Nectar: true })
                found.Add((x, y, z));

        if (found.Count == 0) return null;
        if (found.Count > 1 && last is { } left) found.Remove(left);
        return found[random.Next(found.Count)];
    }

    // Scan scratch, per thread: the tests run several worlds side by side
    [ThreadStatic] private static List<(int X, int Y, int Z)>? _found;
}
