using System;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// The looks of a station that carries upgrades (<see cref="StationUpgrade"/>), baked into its
/// <see cref="BlockType.RotatedModels"/> so the chunk mesher picks them by the state byte like any facing block's
/// (<see cref="BlockType.ShapeIndex"/>): with <c>n</c> upgrades the block holds <c>4 * 2^n</c> shapes, the four facings of
/// every combination of upgrade bits in bit order. A combination draws the model of the last upgrade in it that shows
/// on this half (<see cref="StationUpgrade.Model"/> on the main half, <see cref="StationUpgrade.SideModel"/> on a side
/// half, which reads its main half's list), else the plain model. Main thread, part of the model bake.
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

        var looks = new BakedModel?[upgrades.Length];
        var shows = false;
        foreach (var upgrade in upgrades)
        {
            if ((side ? upgrade.SideModel : upgrade.Model) is not { } model) continue;
            var look = ModelBakeSteps.BakeExtraModel(type, model, $"upgrade '{upgrade.Name}'");
            ModelBakeSteps.ValidateFacingBake(type, look);
            looks[upgrade.Index] = look;
            shows = true;
        }
        if (!shows) return;

        // Each look turns once; every combination that draws it shares its four shapes (the plain ones are the
        // block's own, so a state with no showing upgrade draws exactly what a bare bench does)
        var plain = type.RotatedModels;
        var turned = new BakedModel[]?[upgrades.Length];
        var combinations = 1 << upgrades.Length;
        var shapes = new BakedModel[4 * combinations];
        for (var combination = 0; combination < combinations; combination++)
        {
            var four = plain;
            for (var index = upgrades.Length - 1; index >= 0; index--)
            {
                if ((combination & (1 << index)) == 0 || looks[index] is not { } shown) continue;
                four = turned[index] ??= HorizontalFacing.RotateModels(shown);
                break;
            }
            Array.Copy(four, 0, shapes, 4 * combination, 4);
        }
        type.RotatedModels = shapes;
    }
}
