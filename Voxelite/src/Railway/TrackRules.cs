using System;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// The rules a span keeps (<see cref="TrackLimits"/>), as one judgment shared by the ghost, the authoritative lay and the
/// check after the ground under a span changed: its length, its tightest turn, its steepest grade, room for a cart and
/// its rider along it (two free cells over the bed), and ground under it (<see cref="Supported"/>). GL-free.
/// </summary>
public static class TrackRules
{
    /// <summary>How high over the bed the cells that must be free are looked for: the rails' cell, then the rider's.</summary>
    public const float ClearanceLift = TrackGraph.BodyLift;

    /// <summary>How far apart along a span its ground is looked for, in blocks.</summary>
    public const float SupportStepBlocks = 0.5f;

    /// <summary>Judges a curve against the limits and the blocks.</summary>
    public static TrackVerdict Judge(TrackCurve curve, TrackTerrain terrain, TrackLimits limits)
    {
        if (curve.Length < limits.MinSpanBlocks) return TrackVerdict.TooShort;
        if (curve.Length > limits.MaxSpanBlocks) return TrackVerdict.TooLong;
        if (curve.MinRadius() < limits.MinRadiusBlocks) return TrackVerdict.TooSharp;
        if (curve.MaxGrade() > limits.MaxGrade + 1e-3f) return TrackVerdict.TooSteep;
        if (Clearance(curve, terrain) is { } blocked and not TrackVerdict.Ok) return blocked;
        return Supported(curve, terrain, limits, out _) switch
        {
            null => TrackVerdict.NotLoaded,
            false => TrackVerdict.NoGround,
            true => TrackVerdict.Ok,
        };
    }

    /// <summary>
    /// Whether the ground holds the span up: a solid cell within <see cref="TrackLimits.SupportDepth"/> under its bed at
    /// least every <see cref="TrackLimits.MaxBridgeBlocks"/> along it (shorter gaps are bridged). Null when a cell it
    /// needs is not loaded. When it is false, <paramref name="gap"/> is the first stretch that hangs too long, from the
    /// last point held before it to the next one after.
    /// </summary>
    public static bool? Supported(TrackCurve curve, TrackTerrain terrain, TrackLimits limits, out TrackSection gap)
    {
        gap = default;
        var steps = Math.Max(1, (int)MathF.Ceiling(curve.Length / SupportStepBlocks));
        var stride = curve.Length / steps;
        for (var i = 0; i <= steps; i++)
        {
            var along = i * stride;
            var held = HeldAt(curve.PointAt(along), terrain, limits.SupportDepth);
            var hangs = gap.Length > limits.MaxBridgeBlocks + 1e-3f;
            if (held == null) return hangs ? false : null;
            if (!held.Value)
            {
                gap = gap with { To = along };
                continue;
            }
            if (hangs)
            {
                gap = gap with { To = along };
                return false;
            }
            gap = new TrackSection(along, along);
        }
        return gap.Length <= limits.MaxBridgeBlocks + 1e-3f;
    }

    /// <summary>The cell holding up the bed at <paramref name="point"/>: the first solid one within
    /// <paramref name="depth"/> cells under it, or null when there is none (or it is not loaded).</summary>
    public static (int X, int Y, int Z)? GroundUnder(Vector3 point, TrackTerrain terrain, int depth)
    {
        var (x, top, z) = (point - new Vector3(0f, 0.05f, 0f)).BlockCell();
        for (var y = top; y > top - depth; y--)
            if (terrain.Solid(x, y, z) == true)
                return (x, y, z);
        return null;
    }

    // Whether the bed at a point stands on something: true, false, or null when a cell is not loaded
    private static bool? HeldAt(Vector3 point, TrackTerrain terrain, int depth)
    {
        var (x, top, z) = (point - new Vector3(0f, 0.05f, 0f)).BlockCell();
        for (var y = top; y > top - depth; y--)
        {
            var solid = terrain.Solid(x, y, z);
            if (solid == null) return null;
            if (solid.Value) return true;
        }
        return false;
    }

    // Blocked when a solid cell stands where the rails or a seated rider go, NotLoaded when one is not loaded
    private static TrackVerdict Clearance(TrackCurve curve, TrackTerrain terrain)
    {
        for (var i = 0; i <= curve.Segments; i++)
        {
            var (x, y, z) = (curve.Sample(i) + new Vector3(0f, ClearanceLift, 0f)).BlockCell();
            for (var up = 0; up < 2; up++)
            {
                var solid = terrain.Solid(x, y + up, z);
                if (solid == null) return TrackVerdict.NotLoaded;
                if (solid.Value) return TrackVerdict.Blocked;
            }
        }
        return TrackVerdict.Ok;
    }
}
