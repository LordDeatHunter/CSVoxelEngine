using System;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.RiverCountry;

/// <summary>
/// The river country: about half of every Dynamic jungle, in broad regions of low, open land cut by winding rivers with
/// side arms, fords and small islands, between mud shores. It is a part of <see cref="Biome.Jungle"/>, not a biome of its
/// own: one smooth weight (<see cref="Weight"/>) that blends into the dense jungle. The rivers are the world's own river
/// field (<see cref="WaterBodies"/>), which this opens, widens and splits here, so their levels, banks, valleys, mouths and
/// every rule that keeps clear of a river hold as they do anywhere. Every term is exactly neutral where the weight is 0
/// (and in a Legacy world). A pure, thread-safe function of (x, z) and the seed.
/// </summary>
internal static class JungleRivers
{
    // Salt of the per-column roll that frays the line to the dense jungle
    private const int LineSalt = 0x52434C4E; // RCLN

    private static FastNoiseLite ProvinceNoise = null!;
    private static FastNoiseLite ArmNoise = null!;
    private static FastNoiseLite GroundNoise = null!;

    private static readonly GenerationalCache<(int X, int Z), float> BendCache =
        new(RiverCountryConfig.BendCacheCapacity, RiverCountryConfig.BendCacheGenerations);
    private static readonly Func<(int X, int Z), float> BuildBendFor = BuildBend;

    // The four nodes of the last grid cell a thread read, stamped with the seed's epoch: a chunk column asks for the
    // same cell a thousand times over
    private struct CellMemo
    {
        internal int Epoch, X, Z;
        internal float A, B, C, D;
    }

    [ThreadStatic] private static CellMemo t_cell;

    // The nodes a thread read, one slot to each place of a square that repeats over the world. A node is a few noise reads,
    // far less than a shared cache's locks, and the site verdicts read them all over the map
    private struct NodeSlot
    {
        internal int Epoch, X, Z;
        internal float Value;
    }

    private const int NodeSide = 1 << RiverCountryConfig.NodeSlotShift;
    [ThreadStatic] private static NodeSlot[]? t_nodes;
    private static int _epoch = 1;

    static JungleRivers() => Reseed();

    /// <summary>Builds the noises from the current seed and drops every value derived from the old one. Only from the static
    /// constructor and <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worker thread runs.</summary>
    internal static void Reseed()
    {
        ProvinceNoise = TerrainNoise.MakeNoise(RiverCountryConfig.ProvinceSeedOffset, RiverCountryConfig.ProvinceFrequency);
        ArmNoise = TerrainNoise.MakeNoise(RiverCountryConfig.ArmSeedOffset, RiverCountryConfig.ArmFrequency);
        GroundNoise = TerrainNoise.MakeNoise(RiverCountryConfig.GroundSeedOffset, RiverCountryConfig.GroundFrequency);
        BendCache.Clear();
        _epoch++;
    }

    /// <summary>Whether a world has river country at all.</summary>
    internal static bool Active => RiverCountryConfig.Enabled && HighRivers.Active;

    /// <summary>0..1 how far (x, z) is river country, blended from a coarse grid of nodes (<see cref="BuildNode"/>).</summary>
    internal static float Weight(float x, float z)
    {
        if (!Active) return 0f;
        const int size = 1 << RiverCountryConfig.GridShift;
        var fx = x / size;
        var fz = z / size;
        var gx = (int)MathF.Floor(fx);
        var gz = (int)MathF.Floor(fz);
        ref var cell = ref t_cell;
        if (cell.Epoch != _epoch || cell.X != gx || cell.Z != gz)
        {
            // Built aside: building a node may read this field again
            var (a, b) = (Node(gx, gz), Node(gx + 1, gz));
            var (c, d) = (Node(gx, gz + 1), Node(gx + 1, gz + 1));
            cell = new CellMemo { Epoch = _epoch, X = gx, Z = gz, A = a, B = b, C = c, D = d };
        }
        if (cell.A + cell.B + cell.C + cell.D <= 0f) return 0f;
        var tx = fx - gx;
        return MathUtils.Lerp(MathUtils.Lerp(cell.A, cell.B, tx), MathUtils.Lerp(cell.C, cell.D, tx), fz - gz);
    }

    private static float Node(int gx, int gz)
    {
        ref var slot = ref (t_nodes ??= new NodeSlot[NodeSide * NodeSide])[
            ((gx & (NodeSide - 1)) << RiverCountryConfig.NodeSlotShift) | (gz & (NodeSide - 1))];
        if (slot.Epoch == _epoch && slot.X == gx && slot.Z == gz) return slot.Value;
        var value = BuildNode(gx, gz);
        slot = new NodeSlot { Epoch = _epoch, X = gx, Z = gz, Value = value };
        return value;
    }

    /// <summary>One node of the weight: the province noise times the jungle climate's share, off the sea cliffs, the spawn
    /// clearing and the volcanic province, whose fissures would drain a low bank. It reads noises only, never a height nor a
    /// relief mask, which read it in turn (<see cref="ReliefKept"/>). The sea is not tested, so a river keeps its weight
    /// down to its mouth.</summary>
    private static float BuildNode(int gx, int gz)
    {
        const int size = 1 << RiverCountryConfig.GridShift;
        float x = gx * size, z = gz * size;
        var province = MathUtils.SmoothStep(RiverCountryConfig.ProvinceStart, RiverCountryConfig.ProvinceEnd,
            ProvinceNoise.GetNoise(x, z) + ArmNoise.GetNoise(x, z) * RiverCountryConfig.ProvinceRagged);
        if (province <= 0f) return 0f;
        BiomeClassifier.SampleClimate(x, z, out var temperature, out var humidity);
        var climate = MathUtils.SmoothStep(RiverCountryConfig.JungleShareStart, RiverCountryConfig.JungleShareEnd,
            BiomeClassifier.JungleOf(temperature, humidity));
        if (climate <= 0f) return 0f;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return 0f;
        clear *= 1f - MathUtils.SmoothStep(0f, RiverCountryConfig.VolcanicGone, BiomeClassifier.VolcanicProvince(x, z, 0f));
        if (clear <= 0f) return 0f;

        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        return province * climate * clear * (1f - SeaCliffs.Region(x, z, ocean));
    }

    /// <summary>The share of the highland, cordillera and tableland relief that stands at (x, z): exactly 1 outside the river
    /// country, which lies as a basin among them, down to 0 well inside it.</summary>
    internal static float ReliefKept(float x, float z) =>
        1f - MathUtils.SmoothStep(0f, RiverCountryConfig.ReliefGone, Weight(x, z));

    /// <summary>Whether the jungle column (x, z) grows and wears the river country's plants and ground: its weight past
    /// <see cref="RiverCountryConfig.Line"/>, frayed by a roll so the two forests mix across the line. The biome is the
    /// caller's to ask.</summary>
    internal static bool IsAt(int x, int z)
    {
        var weight = Weight(x, z);
        if (weight <= RiverCountryConfig.Line - RiverCountryConfig.LineFray) return false;
        if (weight >= RiverCountryConfig.Line + RiverCountryConfig.LineFray) return true;
        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ LineSalt), 0);
        return weight + (2f * roll - 1f) * RiverCountryConfig.LineFray > RiverCountryConfig.Line;
    }

    /// <summary>0..1 how far the rivers stand open at (x, z), whatever their rarity mask says.</summary>
    internal static float Opening(float x, float z) =>
        MathUtils.SmoothStep(RiverCountryConfig.OpenStart, RiverCountryConfig.OpenEnd, Weight(x, z));

    /// <summary>The river field's distance from its center line, <paramref name="line"/> being the signed field, with the
    /// side arms joined in: an arm is the same field shifted by a noise, so it leaves the river and comes back to it, at the
    /// river's own level. It narrows to nothing as <paramref name="opening"/> falls, and so does the river itself where the
    /// river country alone lets it run (<paramref name="ownMask"/>, the rarity mask, is lower).</summary>
    internal static float WithArms(float x, float z, float line, float opening, float ownMask) =>
        MathF.Min(MathF.Abs(line), MathF.Abs(ArmLine(x, z, line)) + (1f - opening) * RiverCountryConfig.ArmReach)
        + (1f - MathF.Max(opening, ownMask)) * opening * RiverCountryConfig.Pinch;

    private static float ArmLine(float x, float z, float line) =>
        (line - ArmNoise.GetNoise(x, z) * RiverCountryConfig.ArmReach) * RiverCountryConfig.ArmNarrowing;

    /// <summary>The bed's depth under the river's level: <paramref name="depth"/> outside, and in the river country shallow
    /// runs, pools and fords by the pool noise. A ford is one block of water; heights round toward zero, so the depth
    /// that gives it is less over a <paramref name="raised"/> river than at the sea level.</summary>
    internal static float BedDepth(float x, float z, float depth, bool raised)
    {
        var opening = Opening(x, z);
        if (opening <= 0f) return depth;
        var pool = TerrainNoise.RiverPoolNoise.GetNoise(x, z);
        var own = MathUtils.Lerp(RiverCountryConfig.RunDepth, RiverCountryConfig.PoolDepth, MathUtils.SmoothStep(-0.1f, 0.6f, pool));
        var ford = MathUtils.SmoothStep(-RiverCountryConfig.FordStart, -RiverCountryConfig.FordFull, -pool);
        own = MathUtils.Lerp(own, raised ? RiverCountryConfig.RaisedFordDepth : RiverCountryConfig.SeaLevelFordDepth, ford);
        return MathUtils.Lerp(depth, own, opening);
    }

    /// <summary>0..1 how far a small island lifts the bed out of a channel <paramref name="widthShare"/> times the ordinary
    /// width; 0 outside the river country.</summary>
    internal static float IslandRise(float x, float z, float widthShare)
    {
        var opening = Opening(x, z);
        if (opening <= 0f || widthShare <= RiverCountryConfig.IslandWidthShare) return 0f;
        return opening
               * MathUtils.SmoothStep(RiverCountryConfig.IslandWidthShare, RiverCountryConfig.IslandFullWidthShare, widthShare)
               * MathUtils.SmoothStep(RiverCountryConfig.IslandThreshold, RiverCountryConfig.IslandFull,
                   TerrainNoise.RiverBraidNoise.GetNoise(x, z));
    }

    /// <summary>
    /// The floodplain <paramref name="land"/> with the river's shore sloped into it: from just over the river's
    /// <paramref name="level"/> at the channel's edge (<paramref name="reach"/> 1, in channel half-widths) up to the
    /// ordinary bank, over a strip that is wide on the inside of a bend and narrow elsewhere. It only lowers land, and never
    /// under the level, so the water stays held in; the identity outside the river country.
    /// </summary>
    internal static float WithShore(float x, float z, float land, int level, float reach, float strength)
    {
        if (reach >= RiverCountryConfig.ReachShare || land <= level + RiverCountryConfig.ShoreFoot) return land;
        strength *= Opening(x, z);
        if (strength <= 0f) return land;
        var across = MathF.Max(0f, reach - 1f) / ShoreWidth(x, z);
        if (across >= RiverCountryConfig.ShoreFade) return land;
        var target = level + MathUtils.Lerp(RiverCountryConfig.ShoreFoot, RiverCountryConfig.BankRise, MathF.Min(1f, across));
        if (land <= target) return land;
        // Past the bank's top the slope eases back into land that stands higher
        strength *= 1f - MathUtils.SmoothStep(1f, RiverCountryConfig.ShoreFade, across);
        return MathUtils.Lerp(land, target, strength);
    }

    /// <summary>What the dry column at <paramref name="height"/> wears by a river standing at <paramref name="level"/>,
    /// <paramref name="reach"/> channel half-widths from its middle: mud over the shore out to a ragged edge and on an
    /// island's rim, grass on the bank and the island's crown.</summary>
    internal static RiverGround GroundAt(float x, float z, int height, int level, float reach)
    {
        if (reach >= RiverCountryConfig.ReachShare || height < level) return RiverGround.None;
        var opening = Opening(x, z);
        if (opening <= 0f) return RiverGround.None;
        var ragged = GroundNoise.GetNoise(x, z) * RiverCountryConfig.MudRagged;
        if (opening + ragged < 0.5f) return RiverGround.None;
        if (reach < 1f) return height == level ? RiverGround.Mud : RiverGround.Bank;
        return height <= level + RiverCountryConfig.MudMaxRise && (reach - 1f) / ShoreWidth(x, z) + ragged < 1f
            ? RiverGround.Mud
            : RiverGround.Bank;
    }

    private static float ShoreWidth(float x, float z) =>
        MathUtils.Lerp(RiverCountryConfig.OuterShore, RiverCountryConfig.InnerShore, InsideOfBend(x, z));

    /// <summary>0..1 how far (x, z) lies on the inside of a bend, blended from its own finer grid (<see cref="BuildBend"/>).</summary>
    private static float InsideOfBend(float x, float z)
    {
        const int size = 1 << RiverCountryConfig.BendGridShift;
        var fx = x / size;
        var fz = z / size;
        var gx = (int)MathF.Floor(fx);
        var gz = (int)MathF.Floor(fz);
        var tx = fx - gx;
        return MathUtils.Lerp(
            MathUtils.Lerp(BendCache.GetOrAdd((gx, gz), BuildBendFor), BendCache.GetOrAdd((gx + 1, gz), BuildBendFor), tx),
            MathUtils.Lerp(BendCache.GetOrAdd((gx, gz + 1), BuildBendFor), BendCache.GetOrAdd((gx + 1, gz + 1), BuildBendFor), tx),
            fz - gz);
    }

    /// <summary>One bend node: the curvature of the nearer of the river's and its arm's lines (the divergence of the field's
    /// unit gradient, by central differences), signed so that the side the line curls round counts.</summary>
    private static float BuildBend((int X, int Z) node)
    {
        const float h = RiverCountryConfig.BendProbe;
        float x = node.X << RiverCountryConfig.BendGridShift, z = node.Z << RiverCountryConfig.BendGridShift;
        var line = WaterBodies.RiverLine(x, z);
        var onArm = MathF.Abs(ArmLine(x, z, line)) < MathF.Abs(line);
        var f = onArm ? ArmLine(x, z, line) : line;
        float e = At(h, 0), w = At(-h, 0), s = At(0, h), n = At(0, -h);
        var fx = (e - w) / (2f * h);
        var fz = (s - n) / (2f * h);
        var steep = fx * fx + fz * fz;
        if (steep < 1e-10f) return 0f;
        var fxx = (e - 2f * f + w) / (h * h);
        var fzz = (s - 2f * f + n) / (h * h);
        var fxz = (At(h, h) - At(h, -h) - At(-h, h) + At(-h, -h)) / (4f * h * h);
        var curvature = (fxx * fz * fz - 2f * fxz * fx * fz + fzz * fx * fx) / (steep * MathF.Sqrt(steep));
        // The field falls toward the center of a line it curls round with a positive divergence
        return MathUtils.SmoothStep(RiverCountryConfig.BendStart, RiverCountryConfig.BendFull,
            f > 0f ? -curvature : curvature);

        float At(float dx, float dz)
        {
            var value = WaterBodies.RiverLine(x + dx, z + dz);
            return onArm ? ArmLine(x + dx, z + dz, value) : value;
        }
    }
}
