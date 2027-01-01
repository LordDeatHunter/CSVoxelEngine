using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>The coke ovens' save (<c>stations.json</c>) and wire (<see cref="NetMessage.StationState"/>) shape, over
/// <see cref="CokeOvenManager"/>'s entries.</summary>
internal static class CokeOvenSnapshots
{
    /// <summary>Every tracked oven by content name; one whose anchor block has no save name is skipped.</summary>
    internal static List<StationSaveData.CokeOvenData> Capture(Dictionary<(int X, int Y, int Z), CokeOvenState> ovens)
    {
        var result = new List<StationSaveData.CokeOvenData>();
        foreach (var ((x, y, z), state) in ovens)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (SaveNames.NameOf(state.AnchorId) is not { } anchor) continue;
            result.Add(new StationSaveData.CokeOvenData
            {
                Cell = [x, y, z],
                Anchor = anchor,
                Facing = state.Facing,
                Input = state.Load > 0 ? SaveNames.NameOf(state.InputId) : null,
                Load = state.Load,
                FuelItem = state.Fuel > 0 ? SaveNames.NameOf(state.FuelItemId) : null,
                Fuel = state.Fuel,
                FuelSeconds = state.FuelSeconds,
                Lit = state.Lit,
                BurnLeft = state.BurnLeft,
                Progress = state.Progress,
                Result = state.ResultCount > 0 ? SaveNames.NameOf(state.ResultId) : null,
                ResultCount = state.ResultCount,
                LiquidMl = state.LiquidMl,
            });
        }
        return result;
    }

    /// <summary>Adds the saved ovens to an empty registry. One whose anchor no longer resolves is dropped whole, a load,
    /// fuel or product that no longer resolves is dropped alone. Returns how many things were dropped.</summary>
    internal static int Restore(IReadOnlyList<StationSaveData.CokeOvenData>? saved,
        Dictionary<(int X, int Y, int Z), CokeOvenState> ovens)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key)
                || !SaveNames.TryResolve(data.Anchor, out var anchor) || data.Facing is < 0 or > 3)
            {
                skipped++;
                continue;
            }
            var state = new CokeOvenState
            {
                AnchorId = anchor, Profile = CokeOvenManager.ProfileOf(anchor), Facing = data.Facing,
                FuelSeconds = data.FuelSeconds, Lit = data.Lit, BurnLeft = data.BurnLeft, Progress = data.Progress,
                LiquidMl = data.LiquidMl,
            };
            (state.InputId, state.Load) = Stack(data.Input, data.Load);
            (state.FuelItemId, state.Fuel) = Stack(data.FuelItem, data.Fuel);
            (state.ResultId, state.ResultCount) = Stack(data.Result, data.ResultCount);
            state.Clamp();
            ovens[key] = state;
        }
        return skipped;

        (ushort Id, int Count) Stack(string? name, int count)
        {
            if (count <= 0) return default;
            if (SaveNames.TryResolve(name, out var id)) return (id, count);
            skipped++;
            return default;
        }
    }

    /// <summary>Writes every tracked oven for the station broadcast.</summary>
    internal static void Write(PacketWriter writer, Dictionary<(int X, int Y, int Z), CokeOvenState> ovens)
    {
        var left = Math.Min(ovens.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), state) in ovens)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.AnchorId);
            writer.Write((byte)state.Facing);
            writer.WriteId(state.InputId);
            writer.Write((ushort)state.Load);
            writer.WriteId(state.FuelItemId);
            writer.Write((byte)state.Fuel);
            writer.Write(state.FuelSeconds);
            writer.Write(state.Lit);
            writer.Write(state.BurnLeft);
            writer.Write(state.Progress);
            writer.WriteId(state.ResultId);
            writer.Write((ushort)state.ResultCount);
            writer.Write((ushort)state.LiquidMl);
        }
    }

    /// <summary>Replaces <paramref name="ovens"/> with a snapshot written by <see cref="Write"/>.</summary>
    internal static void Read(PacketReader reader, Dictionary<(int X, int Y, int Z), CokeOvenState> ovens)
    {
        ovens.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var state = new CokeOvenState
            {
                AnchorId = BlockTables.RequireAssigned(reader.ReadId()),
                Facing = reader.ReadByte(),
                InputId = BlockTables.RequireAssigned(reader.ReadId()),
                Load = reader.ReadUInt16(),
                FuelItemId = BlockTables.RequireAssigned(reader.ReadId()),
                Fuel = reader.ReadByte(),
                FuelSeconds = StationNetCodec.ReadFinite(reader),
                Lit = reader.ReadBool(),
                BurnLeft = StationNetCodec.ReadFinite(reader),
                Progress = StationNetCodec.ReadFinite(reader),
                ResultId = BlockTables.RequireAssigned(reader.ReadId()),
                ResultCount = reader.ReadUInt16(),
                LiquidMl = reader.ReadUInt16(),
            };
            if (state.Facing > 3) throw new InvalidDataException("coke oven snapshot out of range");
            state.Profile = CokeOvenManager.ProfileOf(state.AnchorId);
            state.Clamp();
            ovens[key] = state;
        }
    }
}
