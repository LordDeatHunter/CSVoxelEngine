using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Simulation;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// Split convention for the quern block: its model leaves an air gap between the static
/// base (top at y = 6/16) and the spinning plate plus handle (bottom at y = 7/16), so the
/// chunk keeps the base quads and a dynamic entity draws the top quads rotating about the
/// cell center (see <see cref="QuernManager"/>). A quad never straddles the gap, which is
/// what makes the partition exact. Also where the waiting input lies on the spinning top
/// (<see cref="InputSeat"/>), read off the same quads so a reworked model moves it too.
/// </summary>
public static class QuernRenderer
{
    /// <summary>Model-space Y (0..1) of the air gap between the quern's base and its top.</summary>
    public const float SplitY = 6.5f / 16f;

    // How far above the grinding surface a quad has to reach to stand in the input's way (a handle)
    private const float RiseEpsilon = 1e-4f;

    /// <summary>Whether a baked quad belongs to the spinning top: every corner at or above
    /// the gap.</summary>
    public static bool IsTopQuad(BakedQuad quad)
    {
        foreach (var position in quad.Positions)
            if (position.Y < SplitY)
                return false;
        return true;
    }

    /// <summary>
    /// Where the quern's input lies on its runner stone, in the top's own frame (cell-local, 0..1): <paramref name="Surface"/>
    /// is the middle of the grinding surface the input rests on, <paramref name="Across"/> its width in blocks and
    /// <paramref name="Yaw"/> the turn about Y that faces one of its edges to whatever stands up off the surface (the
    /// handle). The input turns with the top, so the seat holds at every angle.
    /// </summary>
    public readonly record struct Seat(Vector3 Surface, float Across, float Yaw);

    /// <summary>
    /// The input's seat on a top built from <paramref name="topQuads"/>: the grinding surface is the widest upward face,
    /// and the input is a square centered on it, an edge turned toward the nearest quad that rises above it (a handle),
    /// as wide as it can be while it stays on the surface and clear of every riser, but never narrower than
    /// <paramref name="minAcross"/>. Throws when the top has no upward face to rest on.
    /// </summary>
    public static Seat InputSeat(IReadOnlyList<BakedQuad> topQuads, float minAcross)
    {
        BakedQuad? surface = null;
        var surfaceArea = 0f;
        foreach (var quad in topQuads)
        {
            if (quad.Face != 4) continue;
            var (min, max) = FootprintOf(quad);
            var area = (max.X - min.X) * (max.Y - min.Y);
            if (area <= surfaceArea) continue;
            surface = quad;
            surfaceArea = area;
        }
        if (surface == null)
            throw new InvalidOperationException("The quern's top has no upward face for its input to rest on.");

        var (surfaceMin, surfaceMax) = FootprintOf(surface);
        var center = (surfaceMin + surfaceMax) * 0.5f;
        var surfaceY = surface.Positions[0].Y;

        // Turn an edge toward the nearest riser, then grow the square until it meets the surface's edge or a riser: a
        // square reaches Reach(...) toward a direction, and a riser lies wholly beyond the plane through its point
        // nearest the center, so a square that stops short of that plane never touches it
        var nearest = float.MaxValue;
        var yaw = 0f;
        foreach (var quad in topQuads)
        {
            if (!RisesAbove(quad, surfaceY)) continue;
            var toward = NearestPoint(quad, center) - center;
            if (toward.Length() >= nearest || toward.LengthSquared() <= 0f) continue;
            nearest = toward.Length();
            yaw = MathF.Atan2(toward.X, toward.Y);
        }

        var half = MathF.Min((surfaceMax.X - center.X) / Reach(yaw, Vector2.UnitX),
            (surfaceMax.Y - center.Y) / Reach(yaw, Vector2.UnitY));
        foreach (var quad in topQuads)
        {
            if (!RisesAbove(quad, surfaceY)) continue;
            var toward = NearestPoint(quad, center) - center;
            var clear = toward.Length();
            half = clear <= 0f ? 0f : MathF.Min(half, clear / Reach(yaw, toward / clear));
        }

        var across = MathF.Max(half * 2f, minAcross);
        return new Seat(new Vector3(center.X, surfaceY, center.Y), across, yaw);
    }

    // How far a square of half width 1, turned by `yaw` (its edges along (cos, -sin) and (sin, cos) on XZ), reaches
    // along the unit `direction`
    private static float Reach(float yaw, Vector2 direction)
    {
        var right = new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw));
        var forward = new Vector2(MathF.Sin(yaw), MathF.Cos(yaw));
        return MathF.Abs(Vector2.Dot(right, direction)) + MathF.Abs(Vector2.Dot(forward, direction));
    }

    private static Vector2 NearestPoint(BakedQuad quad, Vector2 point)
    {
        var (min, max) = FootprintOf(quad);
        return Vector2.Clamp(point, min, max);
    }

    private static bool RisesAbove(BakedQuad quad, float surfaceY)
    {
        foreach (var position in quad.Positions)
            if (position.Y > surfaceY + RiseEpsilon)
                return true;
        return false;
    }

    // A quad's extent on the XZ plane, as (x, z) pairs
    private static (Vector2 Min, Vector2 Max) FootprintOf(BakedQuad quad)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var position in quad.Positions)
        {
            var flat = new Vector2(position.X, position.Z);
            min = Vector2.Min(min, flat);
            max = Vector2.Max(max, flat);
        }
        return (min, max);
    }
}
