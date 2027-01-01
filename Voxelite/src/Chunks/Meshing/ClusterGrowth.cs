using System;
using System.Numerics;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Rolls the pieces of a <see cref="FaceCluster"/> from its hash: a lead spike in a ring of smaller ones, or a few rocks,
/// each clearly smaller than the one before it. Every piece is held inside the face's footprint
/// (<see cref="SurfaceShadingConfig.ClusterHalfSpan"/>).
/// </summary>
internal static class ClusterGrowth
{
    /// <summary>The most pieces one face grows, whatever the shape.</summary>
    internal const int PiecesMax = 1 + SurfaceShadingConfig.CrystalCompanionsMax;

    /// <summary>The most sides a piece has.</summary>
    internal const int SidesMax = BigRockSides;

    private const int LeadSides = 5;
    private const int CompanionSides = 4;
    private const int BigRockSides = 6;
    private const int SmallRockSides = 4;

    /// <summary>Rolls a cluster of <paramref name="shape"/> from <paramref name="hash"/> into <paramref name="pieces"/>
    /// and returns how many there are, the lead spike or the biggest rock first.</summary>
    internal static int Grow(ClusterShape shape, ulong hash, Span<ClusterPiece> pieces) => shape switch
    {
        ClusterShape.Spikes => GrowSpikes(new Rolls(hash), pieces),
        ClusterShape.Rocks => GrowRocks(new Rolls(hash), pieces),
        _ => 0,
    };

    private static int GrowSpikes(Rolls rolls, Span<ClusterPiece> spikes)
    {
        var size = rolls.Next();
        var length = size < SurfaceShadingConfig.CrystalTallShare
            ? rolls.Between(SurfaceShadingConfig.CrystalTallLengthMin, SurfaceShadingConfig.CrystalTallLengthMax)
            : size < SurfaceShadingConfig.CrystalTallShare + SurfaceShadingConfig.CrystalMediumShare
                ? rolls.Between(SurfaceShadingConfig.CrystalMediumLengthMin, SurfaceShadingConfig.CrystalMediumLengthMax)
                : rolls.Between(SurfaceShadingConfig.CrystalLowLengthMin, SurfaceShadingConfig.CrystalLowLengthMax);
        var radius = SurfaceShadingConfig.CrystalRadiusBase + SurfaceShadingConfig.CrystalRadiusPerLength * length;
        spikes[0] = Spike(rolls.Next() * MathF.Tau, rolls.Between(0f, SurfaceShadingConfig.CrystalLeadOffsetMax),
            rolls.Between(0f, SurfaceShadingConfig.CrystalLeadLeanMax), length, radius, rolls.Next() * MathF.Tau, LeadSides);

        const int choices = SurfaceShadingConfig.CrystalCompanionsMax - SurfaceShadingConfig.CrystalCompanionsMin + 1;
        var companions = SurfaceShadingConfig.CrystalCompanionsMin + (int)(rolls.Next() * choices);
        var firstAngle = rolls.Next() * MathF.Tau;
        for (var i = 0; i < companions; i++)
        {
            // Evenly around the lead, each off its place by up to a third of the gap
            var angle = firstAngle + (i + rolls.Between(-1f, 1f) / 3f) * MathF.Tau / companions;
            spikes[i + 1] = Spike(angle,
                rolls.Between(SurfaceShadingConfig.CrystalCompanionOffsetMin, SurfaceShadingConfig.CrystalCompanionOffsetMax),
                rolls.Between(SurfaceShadingConfig.CrystalCompanionLeanMin, SurfaceShadingConfig.CrystalCompanionLeanMax),
                length * rolls.Between(SurfaceShadingConfig.CrystalCompanionLengthMin, SurfaceShadingConfig.CrystalCompanionLengthMax),
                radius * rolls.Between(SurfaceShadingConfig.CrystalCompanionRadiusMin, SurfaceShadingConfig.CrystalCompanionRadiusMax),
                rolls.Next() * MathF.Tau, CompanionSides);
        }
        return companions + 1;
    }

    // A spike rooted `offset` from the face's center toward `angle` and leaning that way by `lean` (a sine)
    private static ClusterPiece Spike(float angle, float offset, float lean, float length, float radius, float turn, int sides)
    {
        var toward = Toward(angle);
        var (root, axis) = Stand(toward * offset, toward * lean, length, radius);
        return new ClusterPiece(root, axis, length, radius, turn, sides);
    }

    private static int GrowRocks(Rolls rolls, Span<ClusterPiece> rocks)
    {
        var more = rolls.Next();
        var count = more < SurfaceShadingConfig.RockFourthShare ? 4 : more < SurfaceShadingConfig.RockThirdShare ? 3 : 2;
        var radius = rolls.Between(SurfaceShadingConfig.RockRadiusMin, SurfaceShadingConfig.RockRadiusMax);
        for (var i = 0; i < count; i++)
        {
            if (i > 0) radius *= rolls.Between(SurfaceShadingConfig.RockShrinkMin, SurfaceShadingConfig.RockShrinkMax);
            var place = i == 0
                ? new Vector2(rolls.Between(-1f, 1f), rolls.Between(-1f, 1f)) * SurfaceShadingConfig.RockBigOffsetMax
                : FreePlace(ref rolls, rocks[..i], radius);
            var height = SurfaceShadingConfig.RockHeightBase + SurfaceShadingConfig.RockHeightPerRadius * radius
                * rolls.Between(SurfaceShadingConfig.RockHeightJitterMin, 1f);
            var lean = Toward(rolls.Next() * MathF.Tau) * rolls.Between(0f, SurfaceShadingConfig.RockLeanMax);
            var (root, axis) = Stand(place, lean, height, radius);
            rocks[i] = new ClusterPiece(root, axis, height, radius, rolls.Next() * MathF.Tau,
                i == 0 ? BigRockSides : SmallRockSides,
                TopRadius: radius * rolls.Between(SurfaceShadingConfig.RockTopShareMin, SurfaceShadingConfig.RockTopShareMax),
                Uneven: SurfaceShadingConfig.RockUneven);
        }
        return count;
    }

    // The first of a few rolled places clear of the rocks already there, or the clearest of them if none is
    private static Vector2 FreePlace(ref Rolls rolls, ReadOnlySpan<ClusterPiece> placed, float radius)
    {
        var limit = SurfaceShadingConfig.ClusterHalfSpan - radius;
        var best = Vector2.Zero;
        var bestClearance = float.MinValue;
        for (var attempt = 0; attempt < SurfaceShadingConfig.RockPlaceTries && bestClearance < 0f; attempt++)
        {
            var place = new Vector2(rolls.Between(-limit, limit), rolls.Between(-limit, limit));
            var clearance = float.MaxValue;
            foreach (var rock in placed)
                clearance = MathF.Min(clearance, Vector2.Distance(place, rock.Root) - rock.Radius - radius);
            if (clearance <= bestClearance) continue;
            (best, bestClearance) = (place, clearance);
        }
        return best;
    }

    private static Vector2 Toward(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(cos, sin);
    }

    // The root and the unit axis of a piece at `place` leaning by `lean` (a sine along each edge), held inside the
    // face's footprint: a lean that would carry its tip out of it is cut short
    private static (Vector2 Root, Vector3 Axis) Stand(Vector2 place, Vector2 lean, float length, float radius)
    {
        var limit = new Vector2(SurfaceShadingConfig.ClusterHalfSpan - radius);
        var root = Vector2.Clamp(place, -limit, limit);
        var tip = Vector2.Clamp(root + lean * length, -limit, limit);
        var lateral = (tip - root) / length;
        return (root, new Vector3(lateral, MathF.Sqrt(1f - lateral.LengthSquared())));
    }

    // The hash's numbers one after another
    private struct Rolls(ulong hash)
    {
        private int _next;

        public float Next() => SplitMix64.Unit(hash, _next++);

        public float Between(float min, float max) => min + (max - min) * Next();
    }
}
