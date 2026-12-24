using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// Shapes the passage between two joined chambers from the pair's hash. Floors far apart join by a drop (a level run from
/// the higher room ending in a lip inside the lower one, under a roof that stays high, so the low end is a tall slot you
/// look down from) or, when the run is long enough, by a slope; floors near level join by a wide arch, a tunnel, a
/// squeeze or a two-storey pair (a tunnel with a second one over it, each opening into both rooms, the upper as a
/// balcony). Each end lies inside its room, so the passage always meets both.
/// </summary>
internal static class ChamberPassages
{
    /// <summary>Adds the passage (or the stacked pair) joining <paramref name="a"/> and <paramref name="b"/>.</summary>
    internal static void Build(in ChamberCandidate a, in ChamberCandidate b, ulong hash, List<ChamberPassage> into)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        var length = MathF.Max(1f, MathF.Sqrt(dx * dx + dz * dz));
        var ux = dx / length;
        var uz = dz / length;
        // Each end sits a third of the way in from its room's center toward the other room
        var ax = a.X + ux * a.Radius * 0.35f;
        var az = a.Z + uz * a.Radius * 0.35f;
        var bx = b.X - ux * b.Radius * 0.35f;
        var bz = b.Z - uz * b.Radius * 0.35f;
        var run = MathF.Max(1f, length - 0.35f * (a.Radius + b.Radius));
        var bend = (SplitMix64.Unit(hash, 1) * 2f - 1f) * ChamberConfig.MaxBend * run;
        var rise = MathF.Abs(a.FloorY - b.FloorY);
        var roll = SplitMix64.Unit(hash, 0);
        var narrow = MathF.Min(a.Radius, b.Radius);
        var phase = SplitMix64.Unit(hash, 8);

        if (rise >= ChamberConfig.DropMinRise && (roll < 0.65f || rise > run * 0.45f))
        {
            // The higher room's end first: the run stays level there and falls inside the lower room
            var aHigh = a.FloorY >= b.FloorY;
            var low = aHigh ? b : a;
            var step = Math.Clamp(1f - 0.55f * low.Radius / run, 0.3f, 0.9f);
            var (w, h) = Size(PassageKind.Drop, hash, narrow);
            // A drop's node room stands on the high run, before the lip
            var (dropNodeT, dropNodeRadius) = Node(hash, run, step * 0.3f, step * 0.7f);
            into.Add(aHigh
                ? new ChamberPassage(ax, a.FloorY, az, bx, b.FloorY, bz, w, h, PassageKind.Drop, step, bend, phase, dropNodeT, dropNodeRadius)
                : new ChamberPassage(bx, b.FloorY, bz, ax, a.FloorY, az, w, h, PassageKind.Drop, step, -bend, phase, dropNodeT, dropNodeRadius));
            return;
        }

        var kind = rise >= ChamberConfig.DropMinRise ? PassageKind.Slope
            : roll < 0.35f ? PassageKind.Arch
            : roll < 0.6f ? PassageKind.Slope
            : roll < 0.82f ? PassageKind.Squeeze
            : PassageKind.Slope;
        var (width, height) = Size(kind, hash, narrow);
        var (nodeT, nodeRadius) = Node(hash, run, 0.35f, 0.65f);
        into.Add(new ChamberPassage(ax, a.FloorY, az, bx, b.FloorY, bz, width, height, kind, 0f, bend, phase, nodeT, nodeRadius));

        // Two storeys: the last share of the near-level tunnels get a second bore over the first, when both rooms are
        // tall enough to take it as a balcony
        var gap = 2f + MathF.Floor(SplitMix64.Unit(hash, 6) * 3f);
        var (upperWidth, upperHeight) = Size(PassageKind.Slope, hash + 7, narrow);
        var upperFloor = height + gap;
        if (roll < 0.82f || upperFloor + upperHeight > MathF.Min(a.Height, b.Height) - 2f) return;
        into.Add(new ChamberPassage(ax, a.FloorY + upperFloor, az, bx, b.FloorY + upperFloor, bz, upperWidth, upperHeight,
            PassageKind.Slope, 0f, -bend * 0.6f, 1f - phase));
    }

    /// <summary>A box no passage joining <paramref name="a"/> and <paramref name="b"/> leaves (padded like a site's
    /// <see cref="ChamberSite.Reach"/>), from the two candidates alone and so roomy.</summary>
    internal static ChamberBox MostBox(in ChamberCandidate a, in ChamberCandidate b)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        var length = MathF.Max(1f, MathF.Sqrt(dx * dx + dz * dz));
        // Rooms nearly over each other: an end can pass the other room's center by its third of the way in. The bow and
        // the S together stray a bend and a half
        var across = 0.35f * MathF.Max(a.Radius, b.Radius) + ChamberConfig.ArchMaxWidth * ChamberPassage.MaxAcross * 1.15f
            + 1.5f * ChamberConfig.MaxBend * length + 3f;
        var low = ChamberBox.Around(a.X, a.FloorY, a.Z, across, 3f, MostRoof);
        return low.Union(ChamberBox.Around(b.X, b.FloorY, b.Z, across, 3f, MostRoof)).Grow(ChamberLayout.Pad);
    }

    // The highest a passage's roof stands over its rooms' floors: an arch at its crown, or a second storey
    private const float MostRoof = 32f;

    // Where along a long run its node room stands, between the shares from and to, and how wide it is; none on a short run
    private static (float T, float Radius) Node(ulong hash, float run, float from, float to)
    {
        if (run < ChamberConfig.NodeMinRun || SplitMix64.Unit(hash, 9) >= ChamberConfig.NodeChance) return (0f, 0f);
        var radius = Math.Clamp(run * ChamberConfig.NodeRunShare, ChamberConfig.NodeMinRadius, ChamberConfig.NodeMaxRadius)
            * MathUtils.Lerp(0.75f, 1.2f, SplitMix64.Unit(hash, 10));
        return (MathUtils.Lerp(from, to, SplitMix64.Unit(hash, 11)), radius);
    }

    // A kind's half width and height, the width never wider than the smaller room can take
    private static (float Width, float Height) Size(PassageKind kind, ulong hash, float narrow)
    {
        var u = SplitMix64.Unit(hash, 3);
        var v = SplitMix64.Unit(hash, 4);
        var (width, height) = kind switch
        {
            PassageKind.Arch => (MathUtils.Lerp(ChamberConfig.ArchMinWidth, ChamberConfig.ArchMaxWidth, u),
                MathUtils.Lerp(ChamberConfig.ArchMinHeight, ChamberConfig.ArchMaxHeight, v)),
            PassageKind.Squeeze => (MathUtils.Lerp(ChamberConfig.SqueezeMinWidth, ChamberConfig.SqueezeMaxWidth, u),
                MathUtils.Lerp(ChamberConfig.SqueezeMinHeight, ChamberConfig.SqueezeMaxHeight, v)),
            _ => (MathUtils.Lerp(ChamberConfig.TunnelMinWidth, ChamberConfig.TunnelMaxWidth, u),
                MathUtils.Lerp(ChamberConfig.TunnelMinHeight, ChamberConfig.TunnelMaxHeight, v)),
        };
        return (MathF.Min(width, MathF.Max(ChamberConfig.SqueezeMinWidth, narrow * 0.7f)), height);
    }
}
