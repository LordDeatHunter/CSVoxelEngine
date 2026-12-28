using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// The rules of where snow lies, shared by the snowfall that lays it and the melt that takes it: which block tops carry
/// a layer (<see cref="CarriesSnow"/>), which small plants a layer buries (<see cref="BuriedBySnow"/>), how hard it snows on a column (<see cref="SnowfallAt"/>, the sky's own
/// <see cref="LocalWeather"/>), how deep a snowfall may build a cell (<see cref="CapAt"/>) and where it is cold enough
/// for snow to keep (<see cref="IsCold"/>). Pure reads, main thread (they read live chunk data).
/// </summary>
public static class SnowCover
{
    /// <summary>
    /// Whether a layer of snow can lie on the block <paramref name="id"/> with <paramref name="state"/> at world cell
    /// (x, y, z): it offers a whole solid top face (<see cref="BlockShape.FillsCellTop"/>), or it is a leaf, which
    /// worldgen snows over too, and it is nothing the player works from above or that keeps itself warm
    /// (<see cref="ShedsSnow"/>). A plant, a fluid, a fence and a bottom slab carry none.
    /// </summary>
    public static bool CarriesSnow(ushort id, byte state, ChunkManager chunks, int x, int y, int z)
    {
        if (id == 0 || BlockType.ById[id] is not { } type || type.Mire != null || ShedsSnow(type)) return false;
        return TreeGenerator.IsLeaf(id) || BlockShape.FillsCellTop(id, state, chunks, x, y, z);
    }

    /// <summary>
    /// Whether falling snow buries <paramref name="type"/>, a small ground-cover plant (tall grass, a fern, a flower, a
    /// shrub) whose cell a placement may take, the way worldgen snow leaves no tufts under it: the layer takes the plant's
    /// cell. A sapling, a crop or a harvestable plant, a vine and anything solid is left alone.
    /// </summary>
    public static bool BuriedBySnow(BlockType type) =>
        type.ReplaceableByPlacement && type.NeedsSupport && !type.Solid && !type.Fluid && !type.SupportAbove
        && !type.SupportAttached && type.Harvest == null && type.Renderer != BlockRenderer.SnowLayers
        && type.SupportBlockId == 0;

    /// <summary>
    /// Whether snow never settles on <paramref name="type"/> whatever its shape: a fluid, a warming block, farmland,
    /// snow itself (a snow cell grows instead), and everything the player uses: a station, a kiln, a chest, a
    /// multiblock, a door or hatch, a waystone, a spell builder, a bellows, a crucible stand, a faucet, a lantern.
    /// </summary>
    public static bool ShedsSnow(BlockType type) =>
        type.Fluid || type.WarmRadius > 0 || type.RandomTick == RandomTickKind.Farmland
        || type.Renderer is BlockRenderer.SnowLayers or BlockRenderer.Multiblock or BlockRenderer.MultiblockPart
        || type.Kiln != null || type.WorkStation != null || type.Chest != null || type.MultiblockFitting != null
        || type.Upgrades.Length > 0 || type.Openable || type.Waystone || type.SpellBuilder || type.IsBellows
        || type.CrucibleStand || type.IsFaucet || type.Lantern;

    /// <summary>How hard snow falls on the column (x, z) under <paramref name="weather"/>, 0..1: the snow part of the
    /// sky's own <see cref="LocalWeather"/> at the ground (below the cloud slab, where all of the weather reaches), so
    /// a warm biome never gets any and a column whose climate is not known gets none.</summary>
    public static float SnowfallAt(IColumnSource columns, in WeatherState weather, int x, int z)
    {
        if (weather.Precipitation <= 0f) return 0f;
        var known = EyeClimate.TryAt(columns, x + 0.5f, z + 0.5f, out var warmth, out var wetness);
        return known ? LocalWeather.Resolve(weather, true, warmth, wetness, 1f).Snow : 0f;
    }

    /// <summary>How hard anything falls on the column (x, z), rain, snow or dust, 0..1.</summary>
    public static float PrecipitationAt(IColumnSource columns, in WeatherState weather, int x, int z)
    {
        if (weather.Precipitation <= 0f && weather.Storm <= 0f) return 0f;
        var known = EyeClimate.TryAt(columns, x + 0.5f, z + 0.5f, out var warmth, out var wetness);
        return LocalWeather.Resolve(weather, known, warmth, wetness, 1f).Precipitation;
    }

    /// <summary>
    /// The deepest a snowfall builds the snow cell (x, y, z), in layers of <paramref name="snow"/>:
    /// <see cref="WeatheringConfig.SnowfallMaxLayers"/>, or the drift worldgen lays there when that is deeper, and
    /// always under the stack's solid height, so grown snow never becomes a block a body stands inside.
    /// </summary>
    public static int CapAt(BlockType snow, int x, int y, int z)
    {
        var natural = SnowGenerator.DepthAt(x, z, y);
        var cap = Math.Max(WeatheringConfig.SnowfallMaxLayers, natural);
        var solidAt = BlockType.StackSolidStateById[snow.Id] is > 0 and var at ? at : snow.StackMax + 1;
        return Math.Min(cap, solidAt - 1);
    }

    /// <summary>
    /// Whether the cell (x, y, z) is cold enough for snow to keep: snow would fall there (the climate's coldness,
    /// <see cref="LocalWeather"/>'s rule) or worldgen lays snow there (<see cref="SnowGenerator.HasSnow"/> over its
    /// altitude-raised cold, so a warm biome's snowy peak keeps its cap).
    /// </summary>
    public static bool IsCold(IColumnSource columns, int x, int y, int z)
    {
        if (EyeClimate.TryAt(columns, x + 0.5f, z + 0.5f, out var warmth, out _)
            && EyeClimate.Coldness(warmth) > WeatherConfig.SnowColdStart)
            return true;
        return SnowGenerator.HasSnow(x, z, SnowGenerator.ColdWeightAt(x, z, y));
    }
}
