using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Startup;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Content;

/// <summary>What every content loader shares: the one <see cref="JsonSerializerOptions"/> (also handed to <see cref="VoxelEngine.Content.Models.ModelLoader"/>), the sorted JSON file listing of a content folder, JSON reading that names the file on failure, and the block/item name-to-id resolution.</summary>
internal static class ContentFiles
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // The sounds of a voice's clip are a dictionary's values, which no attribute reaches
        Converters = { new OneOrManyConverter<VoiceDefinition.ClipDefinition>() }
    };

    /// <summary>The content's JSON files as text, which more than one loader may read.</summary>
    internal static readonly FilesAhead<string> Texts = new(File.ReadAllText, shared: true);

    internal static bool TryResolve(string name, out ushort id)
    {
        if (name.StartsWith("block/", StringComparison.Ordinal))
            return ContentRegistry.BlockIds.TryGetValue(name["block/".Length..], out id);
        if (name.StartsWith("item/", StringComparison.Ordinal))
            return ContentRegistry.ItemIds.TryGetValue(name["item/".Length..], out id);

        // Bare names try blocks first, so a name both a block and an item own resolves to the
        // block; an item/ prefix reaches the item
        return ContentRegistry.BlockIds.TryGetValue(name, out id) || ContentRegistry.ItemIds.TryGetValue(name, out id);
    }

    /// <summary>
    /// <see cref="TryResolve"/> for an item a rule spends by count (a reagent): null for an unknown
    /// name, air, or a tool or gear instance, which no stackable pool holds.
    /// </summary>
    internal static ushort? ResolveStackable(string name)
    {
        if (!TryResolve(name, out var id) || id == BlockType.Air) return null;
        return Inventory.CategoryOf(id) is InventoryCategory.Tools or InventoryCategory.Gear ? null : id;
    }

    /// <summary>The JSON files directly in <paramref name="folder"/>, by name.</summary>
    internal static List<(string Name, string Path)> JsonFilesIn(string folder) =>
        ListJson(folder, SearchOption.TopDirectoryOnly);

    /// <summary>
    /// The JSON files in <paramref name="folder"/> and its subfolders, by name. The subfolders only sort the files for
    /// people: a file's name alone is its id, so the order (and with it every id) does not depend on them, and two files
    /// may not share a name.
    /// </summary>
    internal static List<(string Name, string Path)> JsonFilesUnder(string folder)
    {
        var files = ListJson(folder, SearchOption.AllDirectories);
        for (var i = 1; i < files.Count; i++)
            if (files[i].Name == files[i - 1].Name)
                throw new InvalidOperationException(
                    $"'{files[i - 1].Path}' and '{files[i].Path}' share a name, which is the id of both.");
        return files;
    }

    private static List<(string Name, string Path)> ListJson(string folder, SearchOption depth)
    {
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"Content folder '{folder}' does not exist.");

        return
        [
            .. Directory.GetFiles(folder, "*.json", depth)
                .Select(path => (Name: Path.GetFileNameWithoutExtension(path), Path: path))
                .OrderBy(file => file.Name, StringComparer.Ordinal)
        ];
    }

    internal static T ReadJson<T>(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(Texts.Take(path), JsonOptions)
                   ?? throw new InvalidOperationException($"'{path}' is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"'{path}' is not valid JSON: {e.Message}", e);
        }
    }
}
