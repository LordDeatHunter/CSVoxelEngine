using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// The rules of a burning block, pure and GL-free: where a fire reaches (<see cref="PickReach"/>), how likely a tick is
/// to spread (<see cref="SpreadChance"/>) or to be rained out (<see cref="DouseChance"/>), how long a block burns
/// (<see cref="RollDuration"/>), and what the sky and the water around a cell do to it (<see cref="RainAt"/>,
/// <see cref="OpenToSky"/>, <see cref="Wet"/>). <see cref="BlockFireManager"/> applies them.
/// </summary>
public static class FireRules
{
    // Where a tick's one spread attempt may land, with its weight: like a campfire's sparks, mostly up and sideways,
    // seldom down, and now and then over a one-cell gap
    private static readonly (int X, int Y, int Z, float Weight)[] Reach = BuildReach();
    private static readonly float ReachWeight = TotalWeight();

    // How high over a cell the sky is searched for a roof
    private const int RoofSearch = 48;

    private static (int, int, int, float)[] BuildReach()
    {
        var reach = new System.Collections.Generic.List<(int, int, int, float)>();
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        for (var z = -1; z <= 1; z++)
        {
            var planar = Math.Abs(x) + Math.Abs(z);
            if (planar == 0 && y == 0) continue;
            // Straight up most, then level, then down; a diagonal less than a face neighbor
            var height = y > 0 ? 4f : y == 0 ? 3f : 1f;
            reach.Add((x, y, z, height / (1 + planar)));
        }
        // The gap: two cells off along an axis, with the cell between left free (LineClear)
        reach.Add((0, 2, 0, 1f));
        foreach (var (x, z) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2) }) reach.Add((x, 0, z, 0.5f));
        return reach.ToArray();
    }

    private static float TotalWeight()
    {
        var total = 0f;
        foreach (var entry in Reach) total += entry.Weight;
        return total;
    }

    /// <summary>The offset a spread attempt lands on for the draw <paramref name="roll"/> (0..1).</summary>
    public static (int X, int Y, int Z) PickReach(float roll)
    {
        var at = roll * ReachWeight;
        foreach (var (x, y, z, weight) in Reach)
        {
            at -= weight;
            if (at < 0f) return (x, y, z);
        }
        return (0, 1, 0);
    }

    /// <summary>The farthest any spread attempt lands from its cell along one axis.</summary>
    public const int MaxReach = 2;

    /// <summary>
    /// The chance one tick of a cell with <paramref name="vigor"/> left tries to spread: nothing without vigor, the
    /// full <see cref="FireConfig.SpreadChance"/> at a fresh strike's, less as it runs down, and far less under
    /// <paramref name="rain"/> (0..1 falling on the cell), a <paramref name="storm"/> taking what is left.
    /// </summary>
    public static float SpreadChance(int vigor, float rain, float storm)
    {
        if (vigor <= 0) return 0f;
        var share = MathUtils.Lerp(FireConfig.LastVigorSpread, 1f, MathUtils.Clamp01((vigor - 1f) / (FireConfig.StartVigor - 1f)));
        var wet = MathUtils.Lerp(1f, FireConfig.RainSpreadFactor, MathUtils.Clamp01(rain)) * (1f - MathUtils.Clamp01(storm));
        return FireConfig.SpreadChance * share * wet;
    }

    /// <summary>The chance one tick puts out a cell <paramref name="rain"/> falls on, a <paramref name="storm"/>
    /// adding its own; nothing under a dry sky.</summary>
    public static float DouseChance(float rain, float storm) =>
        MathUtils.Clamp01(rain) * FireConfig.RainDouseChance + MathUtils.Clamp01(storm) * FireConfig.StormDouseChance;

    /// <summary>How long a block of <paramref name="profile"/> burns for the draw <paramref name="roll"/> (0..1).</summary>
    public static float RollDuration(BurnProfile profile, float roll) =>
        profile.BurnSeconds * MathUtils.Lerp(FireConfig.BurnSpreadMin, FireConfig.BurnSpreadMax, roll);

    /// <summary>Whether a fire that is <paramref name="tame"/> (lit by a spell or a burning body) or wild (struck)
    /// may light a block of <paramref name="profile"/>: a tame one takes only kindling.</summary>
    public static bool Takes(BurnProfile? profile, bool tame) => profile != null && (!tame || profile.Kindling);

    /// <summary>
    /// How hard rain or snow falls on the column (x, z) and how much of a storm is over it, both 0..1 (dust is no
    /// water); nothing where the climate is not known.
    /// </summary>
    public static (float Rain, float Storm) RainAt(IColumnSource columns, in WeatherState weather, int x, int z)
    {
        if (weather.Precipitation <= 0f) return (0f, 0f);
        if (!EyeClimate.TryAt(columns, x + 0.5f, z + 0.5f, out var warmth, out var wetness)) return (0f, 0f);
        var local = LocalWeather.Resolve(weather, true, warmth, wetness, 1f);
        return (local.Rain + local.Snow, local.Storm);
    }

    /// <summary>Whether nothing over the cell keeps the rain off it: no solid block but leaves, which drip, up to the
    /// clouds. An unloaded cell on the way counts as a roof.</summary>
    public static bool OpenToSky(ChunkManager chunks, int x, int y, int z)
    {
        var top = Math.Min(y + RoofSearch, WorldGenerationConfig.CloudSlabBottomY - 1);
        if (y >= WorldGenerationConfig.CloudSlabBottomY) return false;
        for (var above = y + 1; above <= top; above++)
        {
            if (!chunks.TryGetCell(x, above, z, out var id, out _)) return above > y + Chunk.Size;
            if (id != 0 && BlockType.IsSolid(id) && !TreeGenerator.IsLeaf(id)) return false;
        }
        return true;
    }

    /// <summary>Whether a cold fluid (water, never lava) lies on or beside the cell, which puts a fire out at once.</summary>
    public static bool Wet(ChunkManager chunks, int x, int y, int z)
    {
        for (var face = 0; face < 6; face++)
        {
            var n = Chunk.CubeFaces[face].normal;
            if (chunks.TryGetCell(x + (int)n.X, y + (int)n.Y, z + (int)n.Z, out var id, out _) && Douses(id)) return true;
        }
        return false;
    }

    /// <summary>The face (an index into <c>Chunk.CubeFaces</c>) whose outward normal is nearest
    /// <paramref name="normal"/>.</summary>
    public static int FaceOf(System.Numerics.Vector3 normal)
    {
        var best = 0;
        for (var face = 1; face < 6; face++)
            if (System.Numerics.Vector3.Dot(Chunk.CubeFaces[face].normal, normal)
                > System.Numerics.Vector3.Dot(Chunk.CubeFaces[best].normal, normal))
                best = face;
        return best;
    }

    /// <summary>Whether the block is a fluid that puts fire out: any that gives no warmth.</summary>
    public static bool Douses(ushort id) => BlockType.IsFluid(id) && BlockType.ById[id] is { WarmRadius: 0 };
}
