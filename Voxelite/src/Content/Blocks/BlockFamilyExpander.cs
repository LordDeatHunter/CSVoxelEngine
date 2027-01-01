using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Loot;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Makes the blocks of every family under <c>assets/data/block_families</c> (<see cref="BlockFamilyDefinition"/>):
/// for each rock in a family's list and each of its parts, a block definition built from the template, the part and
/// the rock's own file, named the rock's prefix plus the part key. Runs in three steps around the registry's load:
/// <see cref="Expand"/> before the ids are handed out (the made blocks take ids like any file), <see cref="ResolveLoot"/>
/// once the loot tables are loaded (a part drops what mining its rock drops: the rock's table, or the rock itself
/// through a table made here; a family whose parts drop themselves is left alone), and <see cref="Publish"/> once the blocks are loaded.
/// </summary>
internal static class BlockFamilyExpander
{
    /// <summary>One made block: its name, the family file it came from, its definition and where it belongs.</summary>
    internal sealed record Made(string Name, string Path, BlockDefinition Definition, string Family, string Rock, string Part);

    /// <summary>Every family's definition and made blocks.</summary>
    internal sealed record Expansion(Dictionary<string, BlockFamilyDefinition> Families, List<Made> Blocks);

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Rock fields a part copies as they are
    private static readonly string[] CopiedFields = ["sfx", "requiresTool", "tools", "material", "emissive", "flammable"];

    /// <summary>Reads every family and makes its blocks' definitions from <paramref name="blockFiles"/>' rocks.</summary>
    internal static Expansion Expand(string folder, List<(string Name, string Path)> blockFiles)
    {
        var families = new Dictionary<string, BlockFamilyDefinition>(StringComparer.Ordinal);
        var made = new List<Made>();
        if (!Directory.Exists(folder)) return new Expansion(families, made);

        var paths = blockFiles.ToDictionary(f => f.Name, f => f.Path, StringComparer.Ordinal);
        var names = new HashSet<string>(paths.Keys, StringComparer.Ordinal);
        foreach (var (family, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<BlockFamilyDefinition>(path);
            if (definition.Template is null || definition.Parts is not { Count: > 0 } || definition.Rocks is not { Count: > 0 }
                || definition.Textures is not { Length: > 0 })
                throw new InvalidOperationException($"Block family '{path}' needs a template, textures, parts and rocks.");
            families[family] = definition;

            foreach (var rock in definition.Rocks)
            {
                if (rock.Rock is null || !paths.TryGetValue(rock.Rock, out var rockPath))
                    throw new InvalidOperationException($"Block family '{path}' lists rock '{rock.Rock}', which is no block.");
                var rockNode = JsonNode.Parse(ContentFiles.Texts.Take(rockPath), documentOptions: DocumentOptions)!.AsObject();
                var tile = RockTile(rockNode, rockPath);
                var label = rock.Label ?? rockNode["name"]?.GetValue<string>() ?? rock.Rock;
                var prefix = rock.Prefix ?? rock.Rock + "_";
                if (rock.Parts?.FirstOrDefault(key => !definition.Parts.ContainsKey(key)) is { } unknown)
                    throw new InvalidOperationException($"Block family '{path}' gives '{rock.Rock}' the part '{unknown}', which it does not have.");
                foreach (var (key, part) in definition.Parts)
                {
                    if (rock.Parts is { } wanted && !wanted.Contains(key)) continue;
                    var name = prefix + key;
                    if (!names.Add(name))
                        throw new InvalidOperationException($"Block family '{path}' makes '{name}', which already exists.");
                    var node = MakeNode(definition, part, rockNode, tile, label, path, key);
                    var block = node.Deserialize<BlockDefinition>(ContentFiles.JsonOptions)
                                ?? throw new InvalidOperationException($"Block family '{path}' made an empty '{name}'.");
                    made.Add(new Made(name, path, block, family, rock.Rock, key));
                }
            }
        }
        return new Expansion(families, made);
    }

    /// <summary>
    /// Gives every made block whose rock names no loot of its own what mining the rock drops: the loot table that
    /// shares the rock's name, else the rock itself through a one-entry table made here. Runs once the loot tables
    /// are loaded and before the blocks are.
    /// </summary>
    internal static void ResolveLoot(Expansion expansion)
    {
        foreach (var block in expansion.Blocks)
        {
            if (block.Definition.Loot is not null || expansion.Families[block.Family].DropsItself == true) continue;
            if (ContentRegistry.LootTables.ContainsKey(block.Rock))
            {
                block.Definition.Loot = block.Rock;
                continue;
            }
            var table = "family/" + block.Rock;
            if (!ContentRegistry.LootTables.ContainsKey(table))
            {
                var drop = JsonSerializer.Deserialize<LootTableDefinition>(
                    $$"""{ "pools": [ { "rolls": 1, "entries": [ { "item": "block/{{block.Rock}}" } ] } ] }""",
                    ContentFiles.JsonOptions)!;
                ContentRegistry.LootTables[table] = LootTableCompiler.CompileLootTable(table, drop, block.Path);
            }
            block.Definition.Loot = table;
        }
    }

    /// <summary>Registers every family's rock-to-part ids once the blocks have their ids.</summary>
    internal static void Publish(Expansion expansion)
    {
        foreach (var (family, definition) in expansion.Families)
        {
            var byRock = new Dictionary<ushort, Dictionary<string, ushort>>();
            foreach (var block in expansion.Blocks.Where(b => b.Family == family))
            {
                var rock = ContentRegistry.BlockIds[block.Rock];
                if (!byRock.TryGetValue(rock, out var parts)) byRock[rock] = parts = new Dictionary<string, ushort>(StringComparer.Ordinal);
                parts[block.Part] = ContentRegistry.BlockIds[block.Name];
            }
            ContentRegistry.BlockFamilies[family] = new BlockFamily(family, byRock,
                definition.Embedded?.Tags ?? [], definition.Embedded?.Blocks ?? []);
        }
    }

    // Template, then the part, then what the rock gives
    private static JsonObject MakeNode(BlockFamilyDefinition definition, JsonObject part, JsonObject rock, string tile,
        string label, string path, string key)
    {
        var node = definition.Template!.DeepClone().AsObject();
        string? partLabel = null;
        string? model = null;
        foreach (var (field, value) in part)
        {
            if (field == "label") partLabel = value?.GetValue<string>();
            else if (field == "model") model = value?.GetValue<string>();
            else node[field] = value?.DeepClone();
        }
        if (model is null)
            throw new InvalidOperationException($"Block family '{path}' part '{key}' names no model.");

        node["name"] = string.IsNullOrEmpty(label) ? partLabel ?? key : $"{label} {partLabel ?? key}";
        var textures = new JsonObject();
        foreach (var variable in definition.Textures!) textures[variable] = tile;
        node["model"] = new JsonObject { ["parent"] = model, ["textures"] = textures };
        foreach (var field in CopiedFields)
            if (rock[field] is { } value) node[field] = value.DeepClone();
        var hardness = rock["hardness"]?.GetValue<float>() ?? BlockType.DefaultHardness;
        node["hardness"] = hardness * (definition.HardnessShare ?? 1f);
        if (definition.DropsItself != true && rock["loot"] is { } loot) node["loot"] = loot.DeepClone();
        return node;
    }

    // The rock's own tile: its model's "all" texture, else its first one
    private static string RockTile(JsonObject rock, string path)
    {
        if (rock["model"]?["textures"] is JsonObject textures)
        {
            if (textures["all"] is { } all) return all.GetValue<string>();
            foreach (var (_, value) in textures)
                if (value is not null) return value.GetValue<string>();
        }
        throw new InvalidOperationException($"Rock '{path}' has no model texture a family part could wear.");
    }
}
