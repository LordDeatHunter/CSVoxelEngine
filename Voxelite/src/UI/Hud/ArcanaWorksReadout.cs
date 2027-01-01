using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// What the look-at label shows over an arcana work, GL-free: on an alembic (either half) a status line when it is
/// stopped (where its steam is missing, or its glass too full for what smelts next), the input
/// smelting and one bar per gas with its units in every layer of it, the highest lying first, against the glass's
/// capacity; on an orb table the aspect it is set to and whether it infuses, the orb standing on it and the orbs waiting.
/// </summary>
public static class ArcanaWorksReadout
{
    /// <summary>The status line of the arcana work at a cell, null when it has none.</summary>
    public static string? Detail(ArcanaWorks works, ChunkManager chunks, ushort blockId, (int X, int Y, int Z) cell)
    {
        switch (ArcanaWorkProfile.Of(blockId)?.Kind)
        {
            case ArcanaWorkKind.Alembic:
                if (AlembicManager.LowerCellOf(chunks, cell) is not { } lower
                    || works.Alembics.StateAt(lower) is not { InputCount: > 0 } alembic) return null;
                return alembic.Full ? "Glass full" : NoSteam(alembic.Steam);
            case ArcanaWorkKind.OrbTable:
                if (works.OrbTables.StateAt(cell) is not { Aspect: { } aspect } table) return "No gas picked";
                return table.Infusing ? $"Infusing {aspect.Name}" : $"Set to {aspect.Name}";
            default:
                return null;
        }
    }

    // Where the steam is missing, null while it steams
    private static string? NoSteam(SteamReach steam) => steam switch
    {
        SteamReach.Steams => null,
        SteamReach.Dry => "No steam: the boiler has no water",
        SteamReach.Unlit => "No steam: the boiler is not lit",
        _ => "No steam: no boiler against it or piped to it",
    };

    /// <summary>The bars of the arcana work at a cell, null when it shows none.</summary>
    public static List<StationBar>? Bars(ArcanaWorks works, ChunkManager chunks, ushort blockId, (int X, int Y, int Z) cell)
    {
        switch (ArcanaWorkProfile.Of(blockId)?.Kind)
        {
            case ArcanaWorkKind.Alembic:
                return AlembicManager.LowerCellOf(chunks, cell) is { } lower && works.Alembics.StateAt(lower) is { } alembic
                    ? Alembic(alembic)
                    : null;
            case ArcanaWorkKind.OrbTable:
                return works.OrbTables.StateAt(cell) is { } table ? Table(table) : null;
            default:
                return null;
        }
    }

    private static List<StationBar>? Alembic(AlembicState alembic)
    {
        var bars = new List<StationBar>();
        if (alembic.InputCount > 0)
            bars.Add(new StationBar($"{Inventory.DisplayName(alembic.InputId)} x{alembic.InputCount}",
                Math.Clamp(alembic.Progress / ArcanaWorksConfig.SmeltSeconds, 0f, 1f), StationBarKind.Progress));
        // Every smelted unit lays its gases on top again, so one gas often lies in many layers
        foreach (var gas in alembic.Gas.Layers.Reverse().Select(l => l.Gas).Distinct())
        {
            var units = alembic.Gas.AmountOf(gas);
            bars.Add(new StationBar($"{(gas.IsGreater ? "Greater " : "")}{gas.Aspect.Name} {units}",
                units / (float)Math.Max(1, alembic.Gas.Capacity), StationBarKind.Fuel));
        }
        return bars.Count > 0 ? bars : null;
    }

    private static List<StationBar>? Table(OrbTableState table)
    {
        var bars = new List<StationBar>();
        if (table.FillingTier > 0)
        {
            var capacity = OrbItem.Capacity(table.FillingTier);
            bars.Add(new StationBar($"Orb {table.Filling.Amount}/{capacity}", table.Filling.Amount / (float)capacity,
                StationBarKind.Progress));
        }
        if (table.EmptyCount > 0)
            bars.Add(new StationBar($"Empty orbs {table.EmptyCount}", table.EmptyCount / (float)ArcanaWorksConfig.TableEmptyCap,
                StationBarKind.Fuel));
        if (table.Filled.Count > 0)
            bars.Add(new StationBar($"Filled orbs {table.Filled.Count}",
                table.Filled.Count / (float)ArcanaWorksConfig.TableFilledCap, StationBarKind.Done));
        return bars.Count > 0 ? bars : null;
    }
}
