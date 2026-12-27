using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Makes the flooded twin (<see cref="FloodedBlocks"/>) of every block file with a <c>floods</c>: the same definition
/// without an item or loot of its own (what takes the block down hands the dry block back), picked as the block, and
/// never burning. Runs before the ids are handed out, since a twin takes one like any file.
/// </summary>
internal static class FloodedTwinExpander
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static List<BlockFamilyExpander.Made> Expand(List<(string Name, string Path)> blockFiles)
    {
        var made = new List<BlockFamilyExpander.Made>();
        foreach (var (name, path) in blockFiles)
        {
            var text = File.ReadAllText(path);
            if (!text.Contains("\"floods\"", StringComparison.Ordinal)) continue;

            var node = JsonNode.Parse(text, documentOptions: DocumentOptions)!.AsObject();
            if (node["floods"] == null) continue;
            if (node["pickAs"] == null) node["pickAs"] = "block/" + name;
            node["hasItem"] = false;
            node["loot"] = "none";
            node["flammable"] = false;
            node.Remove("description");
            var twin = node.Deserialize<BlockDefinition>(ContentFiles.JsonOptions)
                       ?? throw new InvalidOperationException($"Block '{path}' made an empty flooded twin.");
            twin.FloodedTwinOf = name;
            made.Add(new BlockFamilyExpander.Made(name + FloodedBlocks.TwinSuffix, path, twin, "", "", ""));
        }
        return made;
    }
}
