using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Barrels;

namespace VoxelEngine.Saves;

/// <summary>The one save mapping of what is in a barrel, by content name: a placed one in <c>stations.json</c>, a carried one
/// on its item wherever items are saved, and the inventory snapshot of the wire.</summary>
public static class BarrelSaveCodec
{
    /// <summary>The saved shape of <paramref name="contents"/>.</summary>
    internal static StationSaveData.BarrelContentsData Export(in BarrelContents contents) => new()
    {
        Liquids = contents.Liquids.Count == 0 ? null : contents.Liquids.ToDictionary(l => l.Liquid.Name, l => l.Ml),
        Items = contents.Items.Count == 0 ? null
            : contents.Items.Where(i => SaveNames.NameOf(i.Id) != null)
                .Select(i => new PlayerSaveData.StackData { Name = SaveNames.NameOf(i.Id), Count = i.Count }).ToList(),
        Progress = contents.Progress,
    };

    /// <summary>The contents of <paramref name="data"/>, held to what <paramref name="profile"/> can hold. What no longer
    /// resolves is left out and named in <paramref name="dropped"/>.</summary>
    internal static BarrelContents Import(StationSaveData.BarrelContentsData? data, BarrelProfile profile, List<string> dropped)
    {
        if (data == null) return default;
        var liquids = new List<BarrelFill>();
        var room = profile.CapacityMl;
        foreach (var (name, ml) in (data.Liquids ?? []).Take(BarrelContents.MaxKinds))
        {
            if (!BarrelLiquid.TryResolve(name, out var liquid) || !ContentRegistry.IsBarrelLiquid(liquid))
            {
                dropped.Add($"{ml} ml {name}");
                continue;
            }
            var held = Math.Clamp(ml, 0, room);
            liquids.Add(new BarrelFill(liquid, held));
            room -= held;
        }
        var items = new List<BarrelStack>();
        foreach (var stack in (data.Items ?? []).Take(BarrelContents.MaxKinds))
        {
            if (SaveNames.TryResolve(stack.Name, out var id))
                items.Add(new BarrelStack(id, Math.Clamp(stack.Count ?? 0, 0, BarrelParser.MaxStore)));
            else dropped.Add(stack.Name ?? "(no name)");
        }
        var contents = new BarrelContents(liquids, items);
        // Progress of a run the content no longer has would keep the items in for good
        return BarrelRules.Running(contents) == null || !float.IsFinite(data.Progress)
            ? contents
            : contents.WithProgress(Math.Clamp(data.Progress, 0f, 0.999f));
    }

    /// <summary>What a tanning vat of an older save held, as a barrel: its bark is tannin already, the rest of its water is
    /// still water, and a batch it had begun comes out tanned.</summary>
    internal static BarrelContents FromVat(StationSaveData.VatData vat, BarrelProfile profile)
    {
        var liquids = new List<BarrelFill>();
        var items = new List<BarrelStack>();
        var tannin = 0;
        if (SaveNames.TryResolve("item/bark", out var bark) && ContentRegistry.BarrelRecipeForInput(bark) is { ResultMl: > 0 } steep)
        {
            tannin = Math.Clamp(vat.Bark * steep.ResultMl, 0, profile.CapacityMl);
            liquids.Add(new BarrelFill(steep.ResultLiquid, tannin));
            if (vat.Water) liquids.Add(new BarrelFill(steep.Liquid, profile.CapacityMl - tannin));
        }
        if (SaveNames.TryResolve(vat.Input ?? "item/salted_hide", out var hide)
            && ContentRegistry.BarrelRecipeForInput(hide) is { ResultId: not 0 } tan)
            items.Add(new BarrelStack(tan.ResultId,
                Math.Clamp(Math.Max(0, vat.Leather) + Math.Max(0, vat.Hides) * tan.ResultCount, 0, BarrelParser.MaxStore)));
        return new BarrelContents(liquids, items);
    }
}
