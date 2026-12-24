using System;
using VoxelEngine.Audio;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What burns, as a rule over block data instead of a list: a block that names <c>flammable</c> burns as it says
/// (<see cref="FlammableDefinition"/>; the bare <c>true</c> is kindling, a leaf or a plant), and every other block of
/// wood burns as wood without saying so. Wood is a block that sounds like it (<c>sfx: hit_wood</c>) or grows as it
/// (the <c>tree_wood</c> renderer): logs, planks, slabs, stairs, fences, doors, beams, chests and wooden machines.
/// Nothing else burns: grass and dirt neither catch nor carry fire. A wooden block that must not burn writes
/// <c>"flammable": false</c>, and the rule never lights what could not be removed cleanly: a fluid, a cell of a
/// multiblock, an unbreakable or site-locked block.
/// </summary>
public static class BurnRules
{
    /// <summary>The profile of the block <paramref name="definition"/> describes, or null when it never burns.
    /// <paramref name="sfx"/> is its resolved hit sound group.</summary>
    public static BurnProfile? Resolve(BlockDefinition definition, string sfx, BlockRenderer renderer, string path)
    {
        var declared = definition.Flammable;
        if (declared is { Burns: false }) return null;
        var wood = IsWood(sfx, renderer);
        if (declared == null && (!wood || !CanBurnAway(definition, renderer))) return null;

        // Kindling by default when the file says it burns and it is no wood: a leaf, a plant, cloth
        var kindling = declared?.Kindling ?? (declared != null && !wood);
        var soft = declared is { Bare: true } || (declared != null && !wood);
        var profile = new BurnProfile(
            declared?.Catch ?? (soft ? FireConfig.KindlingCatch : FireConfig.WoodCatch),
            declared?.Burn ?? (soft ? FireConfig.KindlingBurnSeconds : FireConfig.WoodBurnSeconds),
            declared?.Ash ?? (wood ? FireConfig.WoodAshChance : 0f),
            kindling,
            declared?.Spills ?? false);
        if (profile.Catch is not (>= 0f and <= 1f) || profile.AshChance is not (>= 0f and <= 1f)
            || !(profile.BurnSeconds > 0f) || !float.IsFinite(profile.BurnSeconds))
            throw new InvalidOperationException(
                $"Block '{path}' has a flammable with catch or ash outside 0..1, or a burn that is not positive.");
        return profile;
    }

    /// <summary>Whether a block with this hit sound and renderer is made of wood.</summary>
    public static bool IsWood(string sfx, BlockRenderer renderer) =>
        sfx == SfxLibrary.WoodGroup || renderer == BlockRenderer.TreeWood;

    // What the wood rule may light without being asked: nothing a burn could not take out whole
    private static bool CanBurnAway(BlockDefinition definition, BlockRenderer renderer) =>
        !(definition.Fluid ?? false) && !(definition.Unbreakable ?? false) && !(definition.SiteLocked ?? false)
        && renderer is not (BlockRenderer.Multiblock or BlockRenderer.MultiblockPart);
}
