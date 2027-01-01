using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Stations;

/// <summary>Reads a block's <c>arcanaWork</c> object (<see cref="ArcanaWorkProfile"/>), refusing an unknown kind, a tier
/// outside 1..2, an alembic that is not the lower half of a two-cell model block and an orb table that is not a plain
/// model block, naming the file.</summary>
internal static class ArcanaWorkParser
{
    internal static ArcanaWorkProfile? Parse(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (definition.ArcanaWork is not { } work) return null;
        var kind = work.Kind switch
        {
            "alembic" => ArcanaWorkKind.Alembic,
            "orb_table" => ArcanaWorkKind.OrbTable,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has arcanaWork kind \"{work.Kind}\"; expected \"alembic\" or \"orb_table\"."),
        };
        var tier = work.Tier ?? 1;
        if (tier is < 1 or > 2)
            throw new InvalidOperationException($"Block '{path}' has arcanaWork tier {tier}; expected 1 or 2.");
        if (renderer != BlockRenderer.Model)
            throw new InvalidOperationException($"Block '{path}' declares arcanaWork with renderer \"{renderer}\"; expected a model block.");
        if (kind == ArcanaWorkKind.Alembic && definition.UpperHalf == null)
            throw new InvalidOperationException($"Block '{path}' is an alembic without an upperHalf for its glass.");
        return new ArcanaWorkProfile(kind, tier);
    }
}
