using System;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>Asymmetric clusters of overlapping lobes form coherent desert rooms inside their own
/// site cells. Long, narrower tunnels are sampled separately by NoiseCaves and can pierce the walls.
/// Cached geometry is immutable and depends only on world-space cell coordinates and seed.</summary>
internal static class DesertCaves
{
    private const int Cell = WorldGenerationConfig.DesertPocketCellBlocks;
    private const int Height = WorldGenerationConfig.DesertPocketCellHeight;
    private readonly record struct Lobe(float X, float Z, float Rx, float Rz, float Cos, float Sin)
    {
        public bool Contains(float x, float z)
        {
            var dx = x - X;
            var dz = z - Z;
            var u = (dx * Cos + dz * Sin) / Rx;
            var w = (dz * Cos - dx * Sin) / Rz;
            return u * u + w * w < 1f;
        }
    }
    private readonly record struct Site(int X, int Y, int Z, int Vertical, float FloorScale, float Roll, float Aspect, float Cos, float Sin, float Phase, float Detail, Lobe[] Lobes);
    private static readonly GenerationalCache<(int X, int Y, int Z, int Seed), Site> Sites = new(
        WorldGenerationConfig.DesertPocketCacheCapacity, WorldGenerationConfig.DesertPocketCacheGenerations);
    private static readonly Func<(int X, int Y, int Z, int Seed), Site> BuildFor = Build;

    // The last site this thread read. A chunk lies inside one site cell (both cell sizes are whole chunks), so the
    // carve of a desert chunk asks for the same site for every cell; the memo skips the shared cache's lookup.
    // A site is a pure function of its key, so this changes nothing but the lookup count
    [ThreadStatic] private static bool t_hasLast;
    [ThreadStatic] private static (int X, int Y, int Z, int Seed) t_lastKey;
    [ThreadStatic] private static Site t_lastSite;

    private static Site Build((int X, int Y, int Z, int Seed) key)
    {
        var h = SplitMix64.Hash(key.X ^ (key.Y * 0x9E37), key.Z, key.Seed ^ 0x5E81);
        var radius = WorldGenerationConfig.DesertPocketMinRadius + (int)(SplitMix64.Mix(h + 1)
            % (ulong)(WorldGenerationConfig.DesertPocketMaxRadius - WorldGenerationConfig.DesertPocketMinRadius + 1));
        var vertical = WorldGenerationConfig.DesertPocketMinHeight + (int)(SplitMix64.Mix(h + 2)
            % (ulong)(WorldGenerationConfig.DesertPocketMaxHeight - WorldGenerationConfig.DesertPocketMinHeight + 1));
        var wall = WorldGenerationConfig.DesertPocketWallBlocks;
        var mx = radius + wall + (int)MathF.Ceiling(WorldGenerationConfig.DesertPocketWallDetail);
        var my = vertical + wall;
        var px = key.X * Cell + mx + (int)(SplitMix64.Mix(h + 3) % (ulong)(Cell - 2 * mx));
        var py = key.Y * Height + my + (int)(SplitMix64.Mix(h + 4) % (ulong)(Height - 2 * my));
        var pz = key.Z * Cell + mx + (int)(SplitMix64.Mix(h + 5) % (ulong)(Cell - 2 * mx));
        var count = WorldGenerationConfig.DesertPocketMinLobes + (int)(SplitMix64.Mix(h + 6)
            % (ulong)(WorldGenerationConfig.DesertPocketMaxLobes - WorldGenerationConfig.DesertPocketMinLobes + 1));
        var lobes = new Lobe[count + 1];
        var phase = SplitMix64.Unit(h, 7) * MathF.Tau;
        var core = WorldGenerationConfig.DesertPocketCoreRadius;
        lobes[0] = new Lobe(0, 0, radius * core, radius * core, 1, 0);
        for (var i = 0; i < count; i++)
        {
            var hash = SplitMix64.Mix(h + (ulong)(8 + i));
            var angle = phase + MathF.Tau * (i + (SplitMix64.Unit(hash, 0) - 0.5f)
                * WorldGenerationConfig.DesertPocketAngleJitter) / count;
            var sin = MathF.Sin(angle);
            var cos = MathF.Cos(angle);
            var offset = MathUtils.Lerp(WorldGenerationConfig.DesertPocketMinOffset,
                WorldGenerationConfig.DesertPocketMaxOffset, SplitMix64.Unit(hash, 1));
            // Each lobe's center lies inside the core. Its farthest horizontal extent is
            // bounded by radius, so the original ownership margin still protects every wall.
            var remaining = radius * (1 - offset);
            var width = MathUtils.Lerp(WorldGenerationConfig.DesertPocketMinWidth, 1f, SplitMix64.Unit(hash, 2));
            lobes[i + 1] = new Lobe(radius * offset * cos, radius * offset * sin,
                remaining, remaining * width, cos, sin);
        }
        return new Site(px, py, pz, vertical,
            MathUtils.Lerp(WorldGenerationConfig.DesertPocketMinFloorScale, 1f, SplitMix64.Unit(h, 13)),
            SplitMix64.Unit(h, 0),
            MathUtils.Lerp(WorldGenerationConfig.DesertPocketMinAspect, 1f, SplitMix64.Unit(h, 14)),
            MathF.Cos(phase), MathF.Sin(phase), SplitMix64.Unit(h, 15) * MathF.Tau,
            MathUtils.Lerp(WorldGenerationConfig.DesertPocketWallDetail * 0.5f,
                WorldGenerationConfig.DesertPocketWallDetail, SplitMix64.Unit(h, 16)), lobes);
    }

    private static Site SiteAt((int X, int Y, int Z, int Seed) key)
    {
        if (t_hasLast && t_lastKey == key) return t_lastSite;
        var site = Sites.GetOrAdd(key, BuildFor);
        t_lastSite = site;
        t_lastKey = key;
        t_hasLast = true;
        return site;
    }

    internal static bool InPocket(int x, int y, int z, float depth, float gate, bool detailed = true)
    {
        if (gate <= 0) return false;
        var cx = MathUtils.FloorToInt(x / (float)Cell);
        var cy = MathUtils.FloorToInt(y / (float)Height);
        var cz = MathUtils.FloorToInt(z / (float)Cell);
        var site = SiteAt((cx, cy, cz, WorldGenerationConfig.Seed));
        var chance = MathUtils.Lerp(WorldGenerationConfig.DesertPocketChanceShallow,
            WorldGenerationConfig.DesertPocketChanceDeep, MathUtils.SmoothStep(WorldGenerationConfig.DesertPocketDepthStart,
                WorldGenerationConfig.DesertPocketDepthEnd, depth));
        if (site.Roll >= chance) return false;
        var dy = (y - site.Y) / (site.Vertical * (y < site.Y ? site.FloorScale : 1f));
        var crossSection = gate * gate - dy * dy;
        if (crossSection <= 0) return false;
        // Taper lobe centers together with their radii: every horizontal slice remains
        // connected through the core, including near the roof and floor.
        var taper = MathF.Sqrt(crossSection);
        var wx = (x - site.X) / taper;
        var wz = (z - site.Z) / taper;
        var dx = wx * site.Cos + wz * site.Sin;
        var dz = (wz * site.Cos - wx * site.Sin) / site.Aspect;
        if (detailed)
        {
            // A continuous radial displacement adds real alcoves and inward shoulders. Each
            // ray still joins the protected core; no independent noise holes fragment the room.
            // Phases and amplitudes vary per site and with height, so walls do
            // not extrude the same scallop through every horizontal slice.
            var distance = MathF.Sqrt(dx * dx + dz * dz);
            var angle = MathF.Atan2(dz, dx);
            var phase = site.Phase + (y - site.Y) * WorldGenerationConfig.DesertPocketDetailYScale;
            var detail = site.Detail * (0.55f * MathF.Sin(7 * angle + phase)
                + 0.3f * MathF.Sin(11 * angle - phase * 1.7f)
                + 0.15f * MathF.Sin(17 * angle + phase * 0.7f));
            var scale = 1f - detail / MathF.Max(distance, WorldGenerationConfig.DesertPocketMinRadius);
            dx *= scale;
            dz *= scale;
        }
        foreach (var lobe in site.Lobes)
            if (lobe.Contains(dx, dz)) return true;
        return false;
    }
}
