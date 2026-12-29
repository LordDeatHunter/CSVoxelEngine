using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Stations;

/// <summary>Parses a block's <c>drying</c> object into a <see cref="DryingProfile"/>, refusing a bad field naming the
/// file: a rack is a plain model block with a horizontal facing, it bears 1..<see cref="MaxPegs"/>, and no two of its
/// <c>hangs</c> have as many pegs, 1..<see cref="MaxPegs"/> of them inside its cell. What it dries is linked later
/// (<see cref="Recipes.DryingLoader"/>).</summary>
internal static class DryingParser
{
    /// <summary>The most pegs a rack may have, and the most weight it may bear.</summary>
    internal const int MaxPegs = 16;

    internal static DryingProfile? Parse(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing, string path)
    {
        if (definition.Drying is not { } drying) return null;
        if (renderer != BlockRenderer.Model || !horizontalFacing)
            throw new InvalidOperationException($"Block '{path}' declares drying; a drying rack is a plain model block with a horizontal facing.");

        var hangs = (drying.Hangs ?? []).Select(h => ParseHang(h, path)).OrderBy(h => h.Count).ToArray();
        if (drying.Capacity is not (>= 1 and <= MaxPegs))
            throw new InvalidOperationException($"Block '{path}' has drying capacity {drying.Capacity}; expected 1..{MaxPegs}.");
        if (hangs.Length == 0 || hangs.DistinctBy(h => h.Count).Count() != hangs.Length)
            throw new InvalidOperationException($"Block '{path}' needs drying hangs, no two of them with as many pegs.");
        if (drying.Crust == null) return new DryingProfile(drying.Capacity.Value, hangs, 0);
        return ContentFiles.TryResolve(drying.Crust, out var crust)
            ? new DryingProfile(drying.Capacity.Value, hangs, crust)
            : throw new InvalidOperationException($"Block '{path}' names drying crust '{drying.Crust}', which is not a registered block or item.");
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
}
