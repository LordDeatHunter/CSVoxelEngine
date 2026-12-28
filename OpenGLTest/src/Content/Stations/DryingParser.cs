using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>Parses a block's <c>drying</c> object into a <see cref="DryingProfile"/>, refusing a bad field naming the
/// file: a rack is a plain model block with a horizontal facing, its items must resolve, its seconds are positive, and every
/// recipe's <c>fits</c> has the one <c>hangs</c> entry with so many pegs, 1..<see cref="MaxPegs"/> of them inside its cell.</summary>
internal static class DryingParser
{
    /// <summary>The most pegs a rack may have.</summary>
    internal const int MaxPegs = 16;

    internal static DryingProfile? Parse(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing, string path)
    {
        if (definition.Drying is not { } drying) return null;
        if (renderer != BlockRenderer.Model || !horizontalFacing)
            throw new InvalidOperationException($"Block '{path}' declares drying; a drying rack is a plain model block with a horizontal facing.");

        var hangs = (drying.Hangs ?? []).Select(h => ParseHang(h, path)).OrderBy(h => h.Count).ToArray();
        var recipes = new List<DryingRecipe>();
        foreach (var dries in drying.Dries ?? [])
        {
            var recipe = ParseRecipe(dries, path);
            if (recipes.Any(r => r.InputId == recipe.InputId))
                throw new InvalidOperationException($"Block '{path}' dries '{dries.Input}' twice.");
            if (hangs.Count(h => h.Count == recipe.Fits) != 1)
                throw new InvalidOperationException($"Block '{path}' fits {recipe.Fits} of '{dries.Input}'; expected one drying hang with so many pegs.");
            recipes.Add(recipe);
        }
        if (recipes.Count == 0) throw new InvalidOperationException($"Block '{path}' has a drying object that dries nothing.");
        return new DryingProfile(recipes, hangs, drying.Crust == null ? (ushort)0 : RequireItem(drying.Crust, "crust", path));
    }

    private static DryingHang ParseHang(BlockDefinition.DryingHangDefinition hang, string path)
    {
        if (hang.Size is not { } size || !float.IsFinite(size) || size is <= 0f or > 1f)
            throw new InvalidOperationException($"Block '{path}' has a drying hang of size {hang.Size}; expected above 0, up to 1.");
        if (hang.Pegs is not { Length: >= 1 and <= MaxPegs } pegs)
            throw new InvalidOperationException($"Block '{path}' has a drying hang of {hang.Pegs?.Length ?? 0} pegs; expected 1..{MaxPegs}.");
        if (pegs.Any(p => p is not { Length: 4 } || !p.All(float.IsFinite) || p.Take(3).Any(v => v is < 0f or > 16f)))
            throw new InvalidOperationException($"Block '{path}' has a drying peg that is no [x, y, z, turn] with its point in 0..16.");
        var turned = Enumerable.Range(0, 4).Select(facing =>
            pegs.Select(p => HorizontalFacing.RotatePoint(new Vector3(p[0], p[1], p[2]) / 16f, facing, 1f)).ToArray()).ToArray();
        return new DryingHang(size, turned, pegs.Select(p => float.DegreesToRadians(p[3])).ToArray());
    }

    private static DryingRecipe ParseRecipe(BlockDefinition.DriesDefinition dries, string path)
    {
        var input = RequireItem(dries.Input, "input", path);
        if (dries.Seconds is not { } seconds || !float.IsFinite(seconds) || seconds <= 0f)
            throw new InvalidOperationException($"Block '{path}' dries '{dries.Input}' in {dries.Seconds} seconds; expected above 0.");
        if (dries.Fits is not { } fits)
            throw new InvalidOperationException($"Block '{path}' does not say how many of '{dries.Input}' fit on it (fits).");
        var result = RequireItem(dries.Result, "result", path);
        if (dries.Catalyst is not { } catalyst) return new DryingRecipe(input, result, seconds, fits, 0, 0);
        if (catalyst.Count is not (>= 1 and <= byte.MaxValue))
            throw new InvalidOperationException($"Block '{path}' dries '{dries.Input}' with {catalyst.Count} of a catalyst; expected 1..{byte.MaxValue}.");
        return new DryingRecipe(input, result, seconds, fits, RequireItem(catalyst.Item, "catalyst", path), (byte)catalyst.Count);
    }

    private static ushort RequireItem(string? name, string field, string path) =>
        name != null && ContentFiles.TryResolve(name, out var id)
            ? id
            : throw new InvalidOperationException($"Block '{path}' names drying {field} '{name}', which is not a registered block or item.");
}
