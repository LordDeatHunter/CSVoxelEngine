using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Which blocks one that spreads (<see cref="BlockType.Spreads"/>) may lie on, read from its <c>spreadWhitelist</c> or its
/// <c>spreadBlacklist</c>: lists of blocks and of tags, a tag named <c>#ore</c>. A block that has both has neither, with a
/// warning at startup.
/// </summary>
internal static class SpreadTargets
{
    /// <summary>One flag per block id, or null for a block that spreads onto every other. Needs the tags loaded.</summary>
    internal static bool[]? Resolve(string block, BlockDefinition definition)
    {
        var (only, never) = (definition.SpreadWhitelist, definition.SpreadBlacklist);
        if (only != null && never != null)
        {
            Log.Warn($"Block '{block}' has both a spreadWhitelist and a spreadBlacklist; ignoring both, so it spreads onto every block.");
            return null;
        }
        if ((only ?? never) is not { } entries) return null;

        var targets = new bool[BlockType.ById.Length];
        Array.Fill(targets, never != null);
        foreach (var id in entries.SelectMany(entry => Members(block, entry)))
            if (id < targets.Length) targets[id] = only != null;
        return targets;
    }

    private static IEnumerable<ushort> Members(string block, string entry)
    {
        if (entry.StartsWith('#'))
            return ContentRegistry.Tags.TryGetValue(entry[1..], out var members)
                ? members
                : throw new InvalidOperationException($"Block '{block}' names tag '{entry}' in its spread list, which does not exist.");
        var name = entry.StartsWith("block/", StringComparison.Ordinal) ? entry["block/".Length..] : entry;
        return ContentRegistry.BlockIds.TryGetValue(name, out var id)
            ? [id]
            : throw new InvalidOperationException($"Block '{block}' names '{entry}' in its spread list, which is not a registered block.");
    }
}
