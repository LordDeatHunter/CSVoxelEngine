using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Dens;

/// <summary>
/// Where the spider dens are and what shape each takes, GL-free and a pure function of (cell, seed): a
/// 2^<see cref="SpiderDenConfig.CellShift"/>-block cell rolls <see cref="SpiderDenConfig.Chance"/> for one den, its
/// center jittered inside the cell's margin at a hashed depth between the barrier and
/// <see cref="SpiderDenConfig.Cover"/> under the ground at its center; a column too shallow or a volcano's ground refuses
/// it. The cavern is an oval shell warped by a lumpy value noise with a flat floor, and a few cracks (narrow worm tunnels)
/// wander out of it so it opens into the caves around and its spiders are never shut in. The stamp
/// (<see cref="SpiderDenStamp"/>), the spawner (which asks <see cref="TryFindAt"/>) and <c>/locate den</c>
/// (<see cref="TryFindNearest"/>) all read the same sites, cached per cell.
/// </summary>
public static class SpiderDenSites
{
    private const int Salt = 0x5D1D;
    private const int WarpSalt = 0x5D1E;
    private const ulong CrackSalt = 0xC4AC4AC4UL;

    private static readonly GenerationalCache<(int X, int Z), DenSite?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), DenSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The den cell <paramref name="cellX"/>, <paramref name="cellZ"/> holds, or false for a cell without one.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out DenSite site)
    {
        site = Cache.GetOrAdd((cellX, cellZ), BuildFor)!;
        return site != null;
    }

    /// <summary>The den whose cavern encloses <paramref name="point"/> (<see cref="DenSite.Encloses"/>), or false.</summary>
    public static bool TryFindAt(Vector3 point, out DenSite site)
    {
        var cellX = (int)MathF.Floor(point.X) >> SpiderDenConfig.CellShift;
        var cellZ = (int)MathF.Floor(point.Z) >> SpiderDenConfig.CellShift;
        for (var cx = cellX - 1; cx <= cellX + 1; cx++)
        for (var cz = cellZ - 1; cz <= cellZ + 1; cz++)
        {
            if (TryGetSite(cx, cz, out site) && site.Encloses(point)) return true;
        }
        site = null!;
        return false;
    }

    /// <summary>The den whose center lies horizontally nearest (<paramref name="x"/>, <paramref name="z"/>) among the
    /// cells within <paramref name="rings"/> of its own, passing over any <paramref name="skip"/> refuses (one under an
    /// imported map), or false when none of them holds one.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out DenSite site, Func<DenSite, bool>? skip = null)
    {
        var cellX = x >> SpiderDenConfig.CellShift;
        var cellZ = z >> SpiderDenConfig.CellShift;
        site = null!;
        var best = double.MaxValue;
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
        {
            if (!TryGetSite(cx, cz, out var candidate) || skip?.Invoke(candidate) == true) continue;
            var dx = (double)candidate.CenterX - x;
            var dz = (double)candidate.CenterZ - z;
            var distance = dx * dx + dz * dz;
            if (distance >= best) continue;
            best = distance;
            site = candidate;
        }
        return site != null;
    }

    /// <summary>The den cells whose sites can reach the chunk at (<paramref name="worldX0"/>, <paramref name="worldZ0"/>).</summary>
    internal static IEnumerable<(int CellX, int CellZ)> CellsReaching(int worldX0, int worldZ0)
    {
        const int reach = SpiderDenConfig.Reach;
        const int shift = SpiderDenConfig.CellShift;
        for (var cx = (worldX0 - reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + reach) >> shift; cx++)
        for (var cz = (worldZ0 - reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + reach) >> shift; cz++)
            yield return (cx, cz);
    }

    /// <summary>
    /// How far world cell (x, y, z) lies through the den's shell: 0 at its center, 1 on its warped wall, more outside.
    /// The oval's radii are the site's, and a value noise lattice of <see cref="SpiderDenConfig.WarpSpacing"/> pushes the
    /// wall in and out by up to <see cref="SpiderDenConfig.WarpAmplitude"/>, so no two dens are smooth bowls.
    /// </summary>
    public static float ShellDistance(DenSite site, int x, int y, int z)
    {
        var dx = (x + 0.5f - site.Center.X) / site.RadiusX;
        var dy = (y + 0.5f - site.Center.Y) / site.RadiusUp;
        var dz = (z + 0.5f - site.Center.Z) / site.RadiusZ;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz)
               + (Warp(x + 0.5f, y + 0.5f, z + 0.5f) - 0.5f) * 2f * SpiderDenConfig.WarpAmplitude;
    }

    // Smooth 3D value noise in 0..1 over a hashed lattice: a pure function of the point and the seed
    private static float Warp(float x, float y, float z)
    {
        const float spacing = SpiderDenConfig.WarpSpacing;
        float gx = x / spacing, gy = y / spacing, gz = z / spacing;
        int ix = (int)MathF.Floor(gx), iy = (int)MathF.Floor(gy), iz = (int)MathF.Floor(gz);
        var fx = Smooth(gx - ix);
        var fy = Smooth(gy - iy);
        var fz = Smooth(gz - iz);
        float Corner(int ox, int oy, int oz) => SplitMix64.Unit(
            SplitMix64.Hash(ix + ox, iz + oz, WorldGenerationConfig.Seed ^ WarpSalt ^ ((iy + oy) * 0x632BE5AB)), 0);
        var x00 = MathUtils.Lerp(Corner(0, 0, 0), Corner(1, 0, 0), fx);
        var x10 = MathUtils.Lerp(Corner(0, 1, 0), Corner(1, 1, 0), fx);
        var x01 = MathUtils.Lerp(Corner(0, 0, 1), Corner(1, 0, 1), fx);
        var x11 = MathUtils.Lerp(Corner(0, 1, 1), Corner(1, 1, 1), fx);
        return MathUtils.Lerp(MathUtils.Lerp(x00, x10, fy), MathUtils.Lerp(x01, x11, fy), fz);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static DenSite? Build(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= SpiderDenConfig.Chance) return null;

        const int margin = SpiderDenConfig.CellMargin;
        var inner = (ulong)((1 << SpiderDenConfig.CellShift) - 2 * margin);
        var x = (cellX << SpiderDenConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 1) % inner);
        var z = (cellZ << SpiderDenConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 2) % inner);
        var radiusX = MathUtils.Lerp(SpiderDenConfig.MinRadius, SpiderDenConfig.MaxRadius, SplitMix64.Unit(hash, 3));
        var radiusZ = radiusX * MathUtils.Lerp(SpiderDenConfig.MinAspect, SpiderDenConfig.MaxAspect, SplitMix64.Unit(hash, 4));
        var radiusUp = radiusX * SpiderDenConfig.HeightShare;
        var below = (int)MathF.Round(radiusUp * SpiderDenConfig.FloorShare);

        var top = RuinPlacement.HeightAt(x, z) - SpiderDenConfig.Cover - (int)MathF.Ceiling(radiusUp);
        var bottom = WorldGenerationConfig.BarrierTopY + SpiderDenConfig.BarrierMargin + below;
        if (top < bottom) return null;
        var y = bottom + (int)(SplitMix64.Unit(hash, 5) * (top - bottom + 1));

        var reachX = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ));
        if (VolcanoSites.IntersectsOwnedBox(x - reachX, y - below, z - reachX, x + reachX,
                y + (int)MathF.Ceiling(radiusUp), z + reachX))
            return null;

        var floorY = y - below;
        return new DenSite(cellX, cellZ, x, y, z, radiusX, radiusZ, radiusUp, floorY, hash,
            BuildCracks(hash, new Vector3(x + 0.5f, floorY + 1.5f, z + 0.5f), radiusX, radiusZ));
    }

    // The cracks leave the cavern low on its wall, spread round it, and wander out: a heading that drifts a little each
    // block, a slope held to the walkable, a bore that narrows as it goes. Kept clear of the barrier.
    private static Worm[] BuildCracks(ulong hash, Vector3 floorCenter, float radiusX, float radiusZ)
    {
        var rng = new SplitMix64(hash ^ CrackSalt);
        var count = rng.NextInt(SpiderDenConfig.MinCracks, SpiderDenConfig.MaxCracks + 1);
        var cracks = new Worm[count];
        var floorY = WorldGenerationConfig.BarrierTopY + SpiderDenConfig.BarrierMargin;
        for (var i = 0; i < count; i++)
        {
            var yaw = i * MathF.Tau / count + rng.NextFloat(-0.4f, 0.4f);
            var pitch = rng.NextFloat(-0.12f, 0.2f);
            var length = rng.NextInt(SpiderDenConfig.MinCrackLength, SpiderDenConfig.MaxCrackLength + 1);
            var radius = rng.NextFloat(SpiderDenConfig.MinCrackRadius, SpiderDenConfig.MaxCrackRadius);
            var at = floorCenter + new Vector3(MathF.Cos(yaw) * radiusX * 0.8f, 0f, MathF.Sin(yaw) * radiusZ * 0.8f);
            var nodes = new CaveNode[length];
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (var k = 0; k < length; k++)
            {
                var r = radius * (1f - 0.35f * k / length);
                nodes[k] = new CaveNode(at, r);
                min = Vector3.Min(min, at - new Vector3(r));
                max = Vector3.Max(max, at + new Vector3(r));
                at += new Vector3(MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Sin(yaw) * MathF.Cos(pitch));
                if (at.Y < floorY) at.Y = floorY;
                yaw += rng.NextFloat(-SpiderDenConfig.CrackYawWander, SpiderDenConfig.CrackYawWander);
                pitch = Math.Clamp(pitch * 0.95f + rng.NextFloat(-0.08f, 0.08f), -SpiderDenConfig.CrackMaxPitch,
                    SpiderDenConfig.CrackMaxPitch);
            }
            cracks[i] = new Worm(nodes, min, max);
        }
        return cracks;
    }
}
