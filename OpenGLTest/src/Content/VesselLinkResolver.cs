using System;
using System.Collections.Generic;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>
/// Links the liquid vessels' item data once every item and molten material exists: a crucible's <c>heatproof</c> flag
/// and <c>emptyForm</c>, and an empty container's <c>liquidForms</c> (the bucket's latex bucket). <see cref="ItemLoader"/>
/// notes each item's fields while it loads; <see cref="Resolve"/> runs after the molten materials and refuses a broken
/// link naming the file. The rules a vessel follows live in <see cref="LiquidVessels"/>.
/// </summary>
internal static class VesselLinkResolver
{
    private static readonly List<(ushort Id, bool Heatproof, string? EmptyForm, Dictionary<string, string>? Forms, string Path)>
        Pending = [];

    /// <summary>Forgets every noted item, for a fresh content load.</summary>
    internal static void Clear() => Pending.Clear();

    /// <summary>Notes item <paramref name="id"/>'s vessel fields for <see cref="Resolve"/>.</summary>
    internal static void Note(ushort id, ItemDefinition definition, string path)
    {
        var crucible = definition.Crucible;
        if (crucible == null && definition.LiquidForms == null) return;
        if (crucible == null && (definition.LiquidForms?.Count ?? 0) == 0) return;
        if (crucible != null && definition.LiquidForms != null)
            throw new InvalidOperationException(
                $"Item '{path}' is a crucible and names liquidForms; only an empty container that is no vessel turns into one.");
        Pending.Add((id, crucible?.Heatproof ?? true, crucible?.EmptyForm, definition.LiquidForms, path));
    }

    /// <summary>Resolves every noted link, and every tapped wood's liquid; throws on a link to nothing, to a hot
    /// material or to a vessel that would not turn back into the container it came from.</summary>
    internal static void Resolve()
    {
        foreach (var type in BlockType.ById)
        {
            if (type?.TapHole is not { } hole) continue;
            var liquid = ContentRegistry.MoltenMaterialByName(hole.LiquidName);
            if (liquid is not { Hot: false })
                throw new InvalidOperationException(
                    $"Block '{type.Name}' wood.tapHole names liquid '{hole.LiquidName}', which is no cold molten material.");
            hole.MaterialId = liquid.Id;
        }

        foreach (var (id, heatproof, emptyForm, forms, path) in Pending)
        {
            var item = ItemRegistry.ById[id];
            item.CrucibleHeatproof = heatproof;
            if (emptyForm != null)
                item.VesselEmptyFormId = ResolveItem(emptyForm, "crucible.emptyForm", path);
            if (forms == null) continue;

            var resolved = new Dictionary<byte, ushort>();
            foreach (var (liquid, target) in forms)
            {
                var material = ContentRegistry.MoltenMaterialByName(liquid)
                               ?? throw new InvalidOperationException(
                                   $"Item '{path}' names liquid '{liquid}' in liquidForms, which is not a molten material.");
                if (material.Hot)
                    throw new InvalidOperationException(
                        $"Item '{path}' names hot material '{liquid}' in liquidForms; only a cold liquid rides in a container that is no crucible.");
                resolved[material.Id] = ResolveItem(target, $"liquidForms.{liquid}", path);
            }
            item.LiquidForms = resolved;
        }

        // A form must be a vessel that holds the liquid and turns back into the container it came from
        foreach (var (id, _, _, forms, path) in Pending)
        {
            if (forms == null) continue;
            foreach (var formId in ItemRegistry.ById[id].LiquidForms.Values)
            {
                var form = ItemRegistry.ById[formId];
                if (form.CrucibleCapacityMl <= 0 || form.CrucibleHeatproof || form.VesselEmptyFormId != id)
                    throw new InvalidOperationException(
                        $"Item '{path}' turns into '{form.SourceName}', which must be a crucible with heatproof false and emptyForm naming this item.");
            }
        }
    }

    private static ushort ResolveItem(string name, string field, string path)
    {
        if (!ContentFiles.TryResolve(name, out var id) || !ItemRegistry.IsItem(id))
            throw new InvalidOperationException($"Item '{path}' names '{name}' in {field}, which is not a registered item.");
        return id;
    }
}
