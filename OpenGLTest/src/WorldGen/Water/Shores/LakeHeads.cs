using System;
using VoxelEngine.WorldGen.Water.Grand;

namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>
/// The trees of a lake's land forms. Every knob, headland and island rolls an amount of its own, from bare to a dense wood
/// (<see cref="Roll"/>), which there takes the place of the land's usual density; the necks and thin tongues stay nearly
/// open. The species and, on a wooded one, the undergrowth are the land's own, or where that is open country the woodland
/// of the same climate (<see cref="WoodlandAt"/>). Spacing, footing and soil stay the trees' own rules.
/// </summary>
internal static class LakeHeads
{
    /// <summary>The chance a column of a head <paramref name="radius"/> blocks across its half roots a tree, rolled from
    /// indices <paramref name="index"/> and the next of its slot.</summary>
    internal static float Roll(ulong slot, int index, float radius)
    {
        var roll = SplitMix64.Unit(slot, index);
        var amount = SplitMix64.Unit(slot, index + 1);
        if ((roll -= GrandLakeConfig.BareHeadShare) < 0f) return 0f;
        // A few trees are counted, whatever the head's size, and a grove on a small islet has at least as many
        var few = MathUtils.Lerp(GrandLakeConfig.FewTreesMin, GrandLakeConfig.FewTreesMax, amount) / (MathF.PI * radius * radius);
        if ((roll -= GrandLakeConfig.FewTreesShare) < 0f) return MathF.Min(GrandLakeConfig.DenseWoodMin, few);
        return roll < GrandLakeConfig.GroveShare
            ? Math.Clamp(few, MathUtils.Lerp(GrandLakeConfig.GroveWoodMin, GrandLakeConfig.GroveWoodMax, amount), GrandLakeConfig.DenseWoodMin)
            : MathUtils.Lerp(GrandLakeConfig.DenseWoodMin, GrandLakeConfig.DenseWoodMax, amount);
    }

    /// <summary>The woodland biome of the climate at (x, z), for a head in open country.</summary>
    internal static Biome WoodlandAt(float x, float z)
    {
        TerrainGenerator.Climate(x, z, out var warmth, out _);
        return warmth < GrandLakeConfig.TaigaWarmth ? Biome.Taiga
            : warmth > GrandLakeConfig.SavannaWarmth ? Biome.Savanna : Biome.Forest;
    }

    /// <summary>Whether (x, z) stands on a land form of a grand or a great lake, with the chance
    /// <paramref name="wood"/> that the column roots a tree and the form's woodland.</summary>
    internal static bool TryWoodAt(float x, float z, out float wood, out Biome woodland)
    {
        if (!GrandLakes.TryForm(x, z, out var shore) && !GreatLakeShores.TryForm(x, z, out shore))
        {
            (wood, woodland) = (0f, Biome.Forest);
            return false;
        }
        (wood, woodland) = (shore.Wood, shore.Flora);
        return true;
    }

    /// <summary>The flora at (x, z) where its biome is <paramref name="biome"/>: a wooded head's woodland in open country,
    /// else the biome itself.</summary>
    internal static Biome FloraBiome(float x, float z, Biome biome) =>
        IsOpen(biome) && TryWoodAt(x, z, out var wood, out var woodland) && wood >= GrandLakeConfig.GroveWoodMin
            ? woodland : biome;

    /// <summary>Whether <paramref name="biome"/> is country without a wood of its own.</summary>
    internal static bool IsOpen(Biome biome) => biome is Biome.Steppe or Biome.Frozen;
}
