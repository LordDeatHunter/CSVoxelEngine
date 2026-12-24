using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Tapping;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The bars under a tap hole in the crosshair: the latex the hole has left (or that it is dry), and, while a sap
/// extractor is in hand, the container in the offhand as it fills ("Latex 240/800 ml"). GL-free, so the HUD and the tests
/// read the same numbers.
/// </summary>
public static class TapReadout
{
    /// <summary>The bars of the cell at (x, y, z), or null when it carries no tap hole.</summary>
    public static List<StationBar>? Bars(TapManager taps, ChunkManager chunks, Inventory inventory, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id]?.TapHole is not { } hole
            || TapHoles.FaceAt(chunks, x, y, z) < 0)
            return null;
        var left = taps.LeftMl(x, y, z, hole);
        var liquid = ContentRegistry.MoltenMaterialById(hole.MaterialId)?.MetalName ?? "Sap";
        var bars = new List<StationBar>
        {
            taps.IsDry(x, y, z, hole)
                ? new StationBar($"Tap hole dry, {liquid.ToLowerInvariant()} returning", left / hole.CapacityMl, StationBarKind.Fuel)
                : new StationBar($"Tap hole {(int)left}/{hole.CapacityMl} ml", left / hole.CapacityMl, StationBarKind.Fuel),
        };
        if (inventory.MainHandItem?.UseAction != ItemUseAction.TapSap || !inventory.OffhandUsable) return bars;
        var stack = inventory.OffhandToolInstance > 0 ? inventory.GetToolStack(inventory.OffhandToolInstance) : null;
        if (stack == null) return bars;
        // An empty bucket reads as what it would turn into, so its bar shows the room it has
        var capacity = stack.Item.CrucibleCapacityMl > 0
            ? stack.Item.CrucibleCapacityMl
            : stack.Item.LiquidForms.TryGetValue(hole.MaterialId, out var formId)
                ? Items.ItemRegistry.TryGet(formId)?.CrucibleCapacityMl ?? 0
                : 0;
        if (capacity <= 0) return bars;
        var held = stack.Item.CrucibleCapacityMl > 0 ? stack.Get<CrucibleComponent>().MoltenOf(hole.MaterialId) : 0;
        bars.Add(new StationBar($"{liquid} {held}/{capacity} ml", Math.Clamp(held / (float)capacity, 0f, 1f),
            StationBarKind.Progress));
        return bars;
    }
}
