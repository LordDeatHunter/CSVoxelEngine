using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// Shapes the chambers of an island's caves and finds the places in its rock (<see cref="SkyCaveRock"/>) that hold them. Pure.
/// </summary>
internal static class SkyCaveChambers
{
    // The directions a chamber's rock is asked in
    private const int Directions = 12;

    /// <summary>A place for a chamber of <paramref name="kind"/> clear of <paramref name="others"/>, as far from them and as much
    /// over or under them as the rock allows, or null.</summary>
    internal static (SkyCaveChamber Chamber, int Node)? Find(SkyCaveRock rock, SkyCaveKind kind, float size, ulong hash, List<SkyCaveChamber> others)
    {
        (SkyCaveChamber, int)? best = null;
        var bestScore = float.MinValue;
        for (var attempt = 0; attempt < SkyCaveConfig.ChamberTries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt);
            var node = rock.Nodes[(int)(SplitMix64.Mix(roll) % (ulong)rock.Nodes.Count)];
            var at = rock.CellOf(node);
            var score = 12f * SplitMix64.Unit(roll, 1);
            // Smaller at every try, so a thin island still gets one
            var chamber = Shape(kind, at, size * MathUtils.Lerp(others.Count > 0 ? 0.8f : 1f, 0.45f, attempt / (float)SkyCaveConfig.ChamberTries), roll);
            score += chamber.Radius;
            foreach (var other in others)
            {
                float dx = at.X - other.X, dz = at.Z - other.Z, dy = Math.Abs(at.Y - other.Y);
                var gap = MathF.Sqrt(dx * dx + dz * dz) - chamber.Radius - other.Radius;
                // Half over one another only where one lies clear under the other
                if (gap < (dy >= chamber.Height + other.Height + 8 ? -8f : 5f))
                {
                    score = float.MinValue;
                    break;
                }

                score += 0.8f * MathF.Min(dy, 26f) + 0.35f * MathF.Min(gap, 40f);
            }

            if (score <= bestScore || !Fits(rock, chamber)) continue;
            (best, bestScore) = ((chamber, node), score);
        }

        return best;
    }

    // Rock under the floor, over the dome and round the wall
    private static bool Fits(SkyCaveRock rock, SkyCaveChamber chamber)
    {
        var (x, y, z) = (chamber.X, chamber.Y, chamber.Z);
        if (!rock.IsRock(x, z, y - SkyCaveConfig.Base, y + (int)chamber.Height + SkyCaveConfig.Roof)) return false;
        for (var i = 0; i < Directions; i++)
        {
            float dx = MathF.Cos(i * MathF.Tau / Directions), dz = MathF.Sin(i * MathF.Tau / Directions);
            var edge = 2f;
            while (chamber.At(dx * edge, dz * edge, 1f).Height > 0f) edge += 1.5f;
            if (!Holds(edge + 2.5f, 4f) || !Holds(edge * 0.6f, chamber.Height * 0.9f)) return false;

            bool Holds(float away, float high) => rock.IsRock(x + (int)MathF.Round(dx * away), z + (int)MathF.Round(dz * away),
                y - SkyCaveConfig.Base, y + (int)high + SkyCaveConfig.Roof);
        }

        return true;
    }

    private static SkyCaveChamber Shape(SkyCaveKind kind, (int X, int Y, int Z) at, float size, ulong roll)
    {
        var turn = Roll(2) * MathF.Tau;
        var (reach, height) = kind switch
        {
            SkyCaveKind.WindTube => (Math.Clamp(size * 0.17f, 6f, 13f), MathUtils.Lerp(6f, 9f, Roll(3))),
            SkyCaveKind.Fissure => (Math.Clamp(size * 0.24f, 9f, 19f), MathUtils.Lerp(9f, 14f, Roll(3))),
            SkyCaveKind.Cavern => (Math.Clamp(size * 0.24f, 9f, 20f), MathUtils.Lerp(5.4f, 7.2f, Roll(3))),
            _ => (Math.Clamp(size * 0.12f, 5f, 8f), MathUtils.Lerp(6f, 8f, Roll(3))),
        };
        SkyCaveChamber.Lobe[] lobes = kind switch
        {
            // A cleft, bent once
            SkyCaveKind.Fissure =>
            [
                Lobe(0f, 0f, reach * 0.62f, MathUtils.Lerp(3.2f, 4.6f, Roll(4)), turn, 1f),
                Lobe(turn, reach * 0.5f, reach * 0.5f, MathUtils.Lerp(2.6f, 3.8f, Roll(5)), turn + MathUtils.Lerp(0.35f, 0.8f, Roll(6)), 0.75f),
            ],
            SkyCaveKind.CrystalPocket => [Lobe(0f, 0f, reach, reach * MathUtils.Lerp(0.8f, 1f, Roll(4)), turn, 1f)],
            _ =>
            [
                Lobe(0f, 0f, reach * 0.74f, reach * MathUtils.Lerp(0.56f, 0.72f, Roll(4)), turn, 1f),
                Lobe(turn + 0.5f, reach * 0.55f, reach * 0.45f, reach * 0.4f, turn, 0.8f),
                Lobe(turn + MathF.PI + MathUtils.Lerp(-0.9f, 0.9f, Roll(5)), reach * 0.55f, reach * 0.42f, reach * 0.36f, turn, 0.7f),
            ],
        };
        return new SkyCaveChamber(at.X, at.Y, at.Z, kind, height, lobes, kind == SkyCaveKind.Cavern ? Pillars(reach, roll) : []);

        float Roll(int index) => SplitMix64.Unit(roll, index);

        static SkyCaveChamber.Lobe Lobe(float toward, float away, float along, float across, float turned, float high) =>
            new(MathF.Cos(toward) * away, MathF.Sin(toward) * away, along, across, MathF.Cos(turned), MathF.Sin(turned), high);
    }

    // The rock left standing in a cavern, off its middle where the ways meet
    private static (float X, float Z, float Radius)[] Pillars(float reach, ulong roll)
    {
        const float spacing = 7.5f;
        var pillars = new List<(float, float, float)>();
        var cells = (int)MathF.Ceiling(reach / spacing);
        for (var cx = -cells; cx <= cells; cx++)
        for (var cz = -cells; cz <= cells; cz++)
        {
            var hash = SplitMix64.Mix(roll + (ulong)((cx + 40) * 100 + cz + 40));
            var x = (cx + 0.7f * (SplitMix64.Unit(hash, 0) - 0.5f)) * spacing;
            var z = (cz + 0.7f * (SplitMix64.Unit(hash, 1) - 0.5f)) * spacing;
            if (x * x + z * z < 20f || SplitMix64.Unit(hash, 2) < 0.25f) continue;
            pillars.Add((x, z, MathUtils.Lerp(0.8f, 1.9f, SplitMix64.Unit(hash, 3))));
        }

        return pillars.ToArray();
    }
}
