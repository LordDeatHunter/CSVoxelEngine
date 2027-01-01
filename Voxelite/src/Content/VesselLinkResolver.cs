using System;
using System.Collections.Generic;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>
/// Links the liquid vessels' item data once every item and molten material exists: a crucible's <c>heatproof</c> and
/// <c>handle</c> flags and <c>emptyForm</c>, an empty container's <c>liquidForms</c> (the iron bucket's latex bucket), the
/// <c>fluidLayer</c> a filled bucket shows, and the block a vessel <c>standsAs</c> on the ground. <see cref="ItemLoader"/>
/// notes each item's fields while it loads; <see cref="Resolve"/> runs after the molten materials and refuses a broken
/// link naming the file. The rules a vessel follows live in <see cref="LiquidVessels"/>.
/// </summary>
internal static class VesselLinkResolver
{
    /// <summary>The key in <c>liquidForms</c> for every hot material that is not named itself.</summary>
    private const string AnyHot = "hot";

    private static readonly List<(ushort Id, ItemDefinition.CrucibleDefinition? Crucible, Dictionary<string, string>? Forms, string Path)>
        Pending = [];

    private static readonly List<(ushort Id, ItemDefinition.FluidLayerDefinition Layer, string Path)> Layers = [];

    private static readonly List<(ushort Id, string Block, string Path)> Standing = [];

    private static readonly List<(ushort Id, ItemDefinition.HoldsDefinition Holds, string Path)> Whole = [];

    /// <summary>Forgets every noted item, for a fresh content load.</summary>
    internal static void Clear()
    {
        Pending.Clear();
        Standing.Clear();
        Layers.Clear();
        Whole.Clear();
    }

    /// <summary>Notes item <paramref name="id"/>'s vessel fields for <see cref="Resolve"/>.</summary>
    internal static void Note(ushort id, ItemDefinition definition, string path)
    {
        if (definition.StandsAs != null) Standing.Add((id, definition.StandsAs, path));
        if (definition.FluidLayer != null) Layers.Add((id, definition.FluidLayer, path));
        if (definition.Holds != null) Whole.Add((id, definition.Holds, path));
        var crucible = definition.Crucible;
        if (crucible == null && (definition.LiquidForms?.Count ?? 0) == 0) return;
        if (crucible != null && definition.LiquidForms != null)
            throw new InvalidOperationException(
                $"Item '{path}' is a crucible and names liquidForms; only an empty container that is no vessel turns into one.");
        Pending.Add((id, crucible, definition.LiquidForms, path));
    }

    /// <summary>Resolves every noted link, and every tapped wood's liquid; throws on a link to nothing or to a
    /// vessel that would not turn back into the container it came from.</summary>
    internal static void Resolve()
    {
        ResolveStanding();
        ResolveLayers();
        ResolveWhole();
        foreach (var type in BlockType.ById)
        {
            if (type?.TapHole is not { } hole) continue;
            var liquid = ContentRegistry.MoltenMaterialByName(hole.LiquidName);
            if (liquid is not { Hot: false })
                throw new InvalidOperationException(
                    $"Block '{type.Name}' wood.tapHole names liquid '{hole.LiquidName}', which is no cold molten material.");
            hole.MaterialId = liquid.Id;
        }

        foreach (var (id, crucible, forms, path) in Pending)
        {
            var item = ItemRegistry.ById[id];
            item.CrucibleHeatproof = crucible?.Heatproof ?? true;
            item.CrucibleHandle = crucible?.Handle ?? false;
            if (crucible?.EmptyForm is { } emptyForm)
                item.VesselEmptyFormId = ResolveItem(emptyForm, "crucible.emptyForm", path);
            if (forms == null) continue;

            var resolved = new Dictionary<byte, ushort>();
            foreach (var (liquid, target) in forms)
            {
                if (liquid == AnyHot) continue;
                var material = ContentRegistry.MoltenMaterialByName(liquid)
                               ?? throw new InvalidOperationException(
                                   $"Item '{path}' names liquid '{liquid}' in liquidForms, which is not a molten material.");
                resolved[material.Id] = ResolveItem(target, $"liquidForms.{liquid}", path);
            }
            if (forms.TryGetValue(AnyHot, out var hotTarget))
            {
                var hotForm = ResolveItem(hotTarget, $"liquidForms.{AnyHot}", path);
                foreach (var material in ContentRegistry.MoltenMaterials)
                    if (material.Hot) resolved.TryAdd(material.Id, hotForm);
            }
            item.LiquidForms = resolved;
        }

        // A form must be a vessel that holds the liquid and turns back into the container it came from, which no fire takes
        foreach (var (id, _, forms, path) in Pending)
        {
            if (forms == null) continue;
            foreach (var (materialId, formId) in ItemRegistry.ById[id].LiquidForms)
            {
                var form = ItemRegistry.ById[formId];
                if (form.CrucibleCapacityMl <= 0 || !form.CrucibleHandle || form.VesselEmptyFormId != id
                    || (!form.CrucibleHeatproof && ContentRegistry.MoltenMaterialById(materialId)!.Hot))
                    throw new InvalidOperationException(
                        $"Item '{path}' turns into '{form.SourceName}', which must be a crucible with a handle and emptyForm naming this item, heatproof for a hot material.");
            }
        }
    }

    private static void ResolveWhole()
    {
        foreach (var (id, holds, path) in Whole)
        {
            if (ContentRegistry.MoltenMaterialByName(holds.Liquid ?? "") is not { Hot: false } liquid)
                throw new InvalidOperationException($"Item '{path}' holds liquid '{holds.Liquid}', which is no cold molten material.");
            if (holds.Ml is < 1 or > 10000)
                throw new InvalidOperationException($"Item '{path}' holds {holds.Ml} ml; expected 1..10000.");
            var item = ItemRegistry.ById[id];
            item.LiquidId = liquid.Id;
            item.LiquidMl = holds.Ml;
            item.LiquidEmptiedId = ResolveItem(holds.Emptied ?? "", "holds.emptied", path);
            item.FuelSeconds = liquid.BurnSeconds * holds.Ml / 1000f;
        }
    }

    private static void ResolveLayers()
    {
        foreach (var (id, layer, path) in Layers)
        {
            if (layer.Liquid == null)
            {
                ItemRegistry.ById[id].FluidLayer = new FluidLayer(layer.Ramp == null ? null : FluidLayer.ParseRamp(layer.Ramp, path));
                continue;
            }
            var material = ContentRegistry.MoltenMaterialByName(layer.Liquid)
                           ?? throw new InvalidOperationException($"Item '{path}' names fluidLayer.liquid '{layer.Liquid}', which is not a molten material.");
            var item = ItemRegistry.ById[id];
            item.FluidLayer = new FluidLayer(material.Ramp);
            item.VesselLiquidId = material.Id;
        }
    }

    // Each standing vessel's block, one item to a block, so a stand whose entry was lost still knows what stood there
    private static void ResolveStanding()
    {
        foreach (var (id, block, path) in Standing)
        {
            if (!ContentFiles.TryResolve(block, out var blockId) || BlockType.ById[blockId] is not { CrucibleStand: true })
                throw new InvalidOperationException($"Item '{path}' names '{block}' in standsAs, which is no block with crucibleStand.");
            if (LiquidVessels.StandingAs(blockId) is { } other)
                throw new InvalidOperationException($"Item '{path}' names '{block}' in standsAs, which '{other.SourceName}' already stands as.");
            ItemRegistry.ById[id].StandsAsId = blockId;
        }
        for (var blockId = 0; blockId < BlockType.ById.Length; blockId++)
            if (BlockType.ById[blockId] is { CrucibleStand: true } type && LiquidVessels.StandingAs((ushort)blockId) == null)
                throw new InvalidOperationException($"Block '{type.Name}' has crucibleStand, but no item names it in standsAs.");
    }

    private static ushort ResolveItem(string name, string field, string path)
    {
        if (!ContentFiles.TryResolve(name, out var id) || !ItemRegistry.IsItem(id))
            throw new InvalidOperationException($"Item '{path}' names '{name}' in {field}, which is not a registered item.");
        return id;
    }
}
