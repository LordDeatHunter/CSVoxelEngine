using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>Parses a block's <c>drying</c> object into a <see cref="DryingProfile"/>, refusing a bad field naming the
/// file: a rack is a plain model block with a horizontal facing, its items must resolve, its seconds are positive and it
/// has 1..<see cref="MaxPegs"/> pegs inside its cell.</summary>
internal static class DryingParser
{
    /// <summary>The most pegs a rack may have.</summary>
    internal const int MaxPegs = 16;

    internal static DryingProfile? Parse(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing, string path)
    {
        if (definition.Drying is not { } drying) return null;
        if (renderer != BlockRenderer.Model || !horizontalFacing)
            throw new InvalidOperationException($"Block '{path}' declares drying; a drying rack is a plain model block with a horizontal facing.");
        if (drying.Pegs is not { Length: >= 1 and <= MaxPegs } pegs)
            throw new InvalidOperationException($"Block '{path}' has {drying.Pegs?.Length ?? 0} drying pegs; expected 1..{MaxPegs}.");
        if (pegs.Any(p => p is not { Length: 3 } || p.Any(v => !float.IsFinite(v) || v is < 0f or > 16f)))
            throw new InvalidOperationException($"Block '{path}' has a drying peg that is no [x, y, z] in 0..16.");

        var recipes = new List<DryingRecipe>();
        foreach (var dries in drying.Dries ?? [])
        {
            var input = RequireItem(dries.Input, "input", path);
            if (recipes.Any(r => r.InputId == input))
                throw new InvalidOperationException($"Block '{path}' dries '{dries.Input}' twice.");
            if (dries.Seconds is not { } seconds || !float.IsFinite(seconds) || seconds <= 0f)
                throw new InvalidOperationException($"Block '{path}' dries '{dries.Input}' in {dries.Seconds} seconds; expected above 0.");
            recipes.Add(new DryingRecipe(input, RequireItem(dries.Result, "result", path), seconds));
        }
        if (recipes.Count == 0) throw new InvalidOperationException($"Block '{path}' has a drying object that dries nothing.");

        var turned = Enumerable.Range(0, 4).Select(facing =>
            pegs.Select(p => HorizontalFacing.RotatePoint(new Vector3(p[0], p[1], p[2]) / 16f, facing, 1f)).ToArray()).ToArray();
        return new DryingProfile(recipes, turned);
    }

    private static ushort RequireItem(string? name, string field, string path) =>
        name != null && ContentFiles.TryResolve(name, out var id)
            ? id
            : throw new InvalidOperationException($"Block '{path}' names drying {field} '{name}', which is not a registered block or item.");
}
