using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// The looks of a station that carries upgrades (<see cref="StationUpgrade"/>), baked into its
/// <see cref="BlockType.RotatedModels"/> so the chunk mesher picks them by the state byte like any facing block's
/// (<see cref="BlockType.ShapeIndex"/>): with <c>n</c> upgrades the block holds <c>4 * 2^n</c> shapes, the four facings of
/// every combination of upgrade bits in bit order. An upgrade's model (<see cref="StationUpgrade.Model"/> on the main
/// half, <see cref="StationUpgrade.SideModel"/> on a side half, which reads its main half's list) is the plain model with
/// the upgrade's own elements after it, so a combination draws the plain model and what each upgrade in it adds. Main
/// thread, part of the model bake.
/// </summary>
internal static class StationUpgradeModels
{
    /// <summary>
    /// Replaces <paramref name="type"/>'s four facing models with the shapes for every upgrade combination, when it or
    /// the main half it is the side of lists upgrades and any of them shows on it; otherwise leaves it alone.
    /// Its four plain facing shapes are the ones already baked.
    /// </summary>
    internal static void Bake(BlockType type)
    {
        var side = type.SideMainId != 0;
        var upgrades = side ? BlockType.ById[type.SideMainId]?.Upgrades ?? [] : type.Upgrades;
        if (upgrades.Length == 0 || type.RotatedModels == null) return;

        var plain = type.RotatedModels;
        var added = new BakedQuad[upgrades.Length][];
        var showing = 0;
        foreach (var upgrade in upgrades)
        {
            if ((side ? upgrade.SideModel : upgrade.Model) is not { } model) continue;
            var look = ModelBakeSteps.BakeExtraModel(type, model, $"upgrade '{upgrade.Name}'");
            ModelBakeSteps.ValidateFacingBake(type, look);
            added[upgrade.Index] = AddedQuads(type, upgrade, plain[0], look);
            showing |= 1 << upgrade.Index;
        }
        if (showing == 0) return;

        // Combinations that show the same upgrades on this half share their four shapes, and one that shows none has the
        // block's own, so it draws exactly what a bare bench does
        var turned = new Dictionary<int, BakedModel[]> { [0] = plain };
        var combinations = 1 << upgrades.Length;
        var shapes = new BakedModel[4 * combinations];
        for (var combination = 0; combination < combinations; combination++)
        {
            var shown = combination & showing;
            if (!turned.TryGetValue(shown, out var four))
            {
                var quads = plain[0].Quads.Concat(upgrades.Where(u => (shown & (1 << u.Index)) != 0)
                    .SelectMany(u => added[u.Index]));
                four = turned[shown] = HorizontalFacing.RotateModels(plain[0] with { Quads = [.. quads] });
            }
            Array.Copy(four, 0, shapes, 4 * combination, 4);
        }
        type.RotatedModels = shapes;
    }

    // What an upgrade's look adds: the quads after the plain model's, which it has to start with
    private static BakedQuad[] AddedQuads(BlockType type, StationUpgrade upgrade, BakedModel plain, BakedModel look)
    {
        var own = plain.Quads.Length;
        if (look.Quads.Length <= own || !look.Quads.Take(own).Zip(plain.Quads)
                .All(pair => pair.First.Positions.AsSpan().SequenceEqual(pair.Second.Positions)))
            throw new InvalidOperationException(
                $"The model of upgrade '{upgrade.Name}' of block '{type.Name}' has to be the plain model's elements followed by its own.");
        return look.Quads[own..];
    }
}
