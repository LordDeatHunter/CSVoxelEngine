using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>
/// The line a barrel's fuse lies along, GL-free, in the barrel's cell (0..1): its first piece of rope comes out of the powder,
/// up the wall and over the rim, and the others hang down from there and wind once around the barrel, about a side of it each,
/// so its length can be read from any side. It burns from the outer end inward. Drawn by <c>BarrelPass</c>; the sparks and the
/// light of a lit one are at its end (<see cref="Entities.PrimedBlock.Spark"/>).
/// </summary>
public static class BarrelFuse
{
    private const float Unit = 1f / 16f;

    /// <summary>How thick the rope is, in blocks.</summary>
    public const float Width = 1.4f * Unit;

    // From the barrel's middle to the rope around it: on the staves, and inside the block however wide the rope is
    private const float Reach = 0.5f - Width / 2f;
    // Heights of its middle: over the rim, where the first piece ends, and where the winding begins and ends
    private const float RimY = 16.4f * Unit;
    private const float HangY = 14.2f * Unit;
    private const float WindTopY = 10.6f * Unit;
    private const float WindEndY = 5.4f * Unit;

    private const int Sides = 8;
    // How many sides the longest fuse goes along after the half it begins on
    private const float WoundSides = 6.5f;

    /// <summary>The bends of the fuse and its two ends, from the powder out, for a barrel <paramref name="powderShare"/> full
    /// of powder (0..1) with <paramref name="ropes"/> pieces of rope left; a single point without any.</summary>
    public static List<Vector3> LineOf(BarrelProfile barrel, float powderShare, float ropes)
    {
        var inner = barrel.Width / 2f - Width / 2f;
        var powderY = barrel.FloorY + (barrel.BrimY - barrel.FloorY) * powderShare + Width / 2f;
        List<Vector3> whole = [At(0.06f, powderY), At(inner, powderY), At(inner, RimY), At(Reach, RimY), At(Reach, HangY)];
        var first = LengthOf(whole);
        whole.Add(At(Reach, WindTopY));
        Wind(whole);

        var most = Math.Max(1, barrel.Fuse?.Cap ?? 1);
        var length = first * Math.Clamp(ropes, 0f, 1f);
        if (ropes > 1f) length += (LengthOf(whole) - first) * MathF.Min(1f, (ropes - 1f) / Math.Max(1, most - 1));
        return Cut(whole, length);
    }

    /// <summary>The outer end of the fuse, where it burns.</summary>
    public static Vector3 EndOf(BarrelProfile barrel, float powderShare, float ropes) => LineOf(barrel, powderShare, ropes)[^1];

    // Straight out of the middle toward the south side, where the fuse goes over the rim
    private static Vector3 At(float outward, float y) => new(0.5f, y, 0.5f + outward);

    // Along the sides toward the east, a little lower all the way
    private static void Wind(List<Vector3> line)
    {
        var side = 2f * Reach * MathF.Tan(MathF.PI / Sides);
        var corner = Reach / MathF.Cos(MathF.PI / Sides);
        const float total = 0.5f + WoundSides;
        for (var gone = 0.5f; gone < total; gone++)
            line.Add(Corner(gone));
        // The last side is only gone along by half
        line.Add(Vector3.Lerp(Corner(total - 0.5f), Corner(total + 0.5f), 0.5f) with { Y = WindEndY });

        Vector3 Corner(float sides)
        {
            var angle = MathF.PI / 2f - MathF.Tau * sides / Sides;
            return new Vector3(0.5f + corner * MathF.Cos(angle), MathUtils.Lerp(WindTopY, WindEndY, sides / total),
                0.5f + corner * MathF.Sin(angle));
        }
    }

    private static float LengthOf(List<Vector3> line)
    {
        var length = 0f;
        for (var i = 1; i < line.Count; i++) length += Vector3.Distance(line[i - 1], line[i]);
        return length;
    }

    // The first of the line; an end shorter than half the rope is thick is left off, as it would not clear its own bend
    private static List<Vector3> Cut(List<Vector3> line, float length)
    {
        List<Vector3> kept = [line[0]];
        for (var i = 1; i < line.Count && length > Width / 2f; i++)
        {
            var piece = Vector3.Distance(line[i - 1], line[i]);
            kept.Add(piece <= length ? line[i] : Vector3.Lerp(line[i - 1], line[i], length / piece));
            length -= piece;
        }
        return kept;
    }
}
