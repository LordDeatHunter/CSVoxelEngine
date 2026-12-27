using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation;

/// <summary>
/// The kiln registry's save (<c>stations.json</c>) and wire (<see cref="NetMessage.StationState"/>) shape, over
/// <see cref="KilnManager"/>'s entries: fuel, fire, crucible or smeltery contents and its pick, melt, bake chamber and
/// carburizer. Pure apart from the content-name lookups; <see cref="KilnManager"/> forwards to it.
/// </summary>
internal static class KilnSnapshots
{
    /// <summary>Every tracked kiln by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>). A kiln whose anchor block has no save name is
    /// skipped.</summary>
    internal static List<StationSaveData.KilnData> Capture(
        Dictionary<(int X, int Y, int Z), KilnManager.KilnState> kilns)
    {
        var result = new List<StationSaveData.KilnData>();
        foreach (var ((x, y, z), state) in kilns)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (SaveNames.NameOf(state.AnchorId) is not { } anchor) continue;
            result.Add(new StationSaveData.KilnData
            {
                Cell = [x, y, z],
                Anchor = anchor,
                Facing = state.Facing,
                Fuel = state.Fuel,
                FuelItem = SaveNames.NameOf(state.FuelItemId),
                FuelSeconds = state.FuelSeconds,
                LiquidMl = state.LiquidMl,
                Lit = state.Lit,
                BurnLeft = state.BurnLeft,
                Crucible = state.HasCrucible ? SaveNames.NameOf(state.CrucibleItemId) : null,
                Contents = KilnManager.HoldsMetal(state) && !state.Contents.IsEmpty ? CrucibleSaveCodec.Export(state.Contents) : null,
                Selected = state.SelectedMaterial != 0 ? SaveNames.MaterialNameOf(state.SelectedMaterial) : null,
                MeltLeft = state.MeltLeft,
                BakeInput = state.Bake.InputCount > 0 ? SaveNames.NameOf(state.Bake.InputId) : null,
                BakeCount = state.Bake.InputCount,
                BakeLeft = state.Bake.BakeLeft,
                BakeResult = state.Bake.ResultCount > 0 ? SaveNames.NameOf(state.Bake.ResultId) : null,
                BakeResultCount = state.Bake.ResultCount,
                Carburize = state.Profile.Carburize != null && !state.Carburizer.IsEmpty
                    ? [state.Carburizer.Blooms, state.Carburizer.Coke, state.Carburizer.Done]
                    : null,
                CarburizeProgress = state.Carburizer.Progress,
                CarburizeHeat = state.Carburizer.Heat,
                Retort = state.Carburizer.Fitted,
            });
        }
        return result;
    }

    /// <summary>Adds the kilns saved by <see cref="Capture"/> to an empty registry. A kiln whose
    /// anchor no longer resolves, or whose numbers are out of range, is dropped; a fuel, crucible or
    /// metal that no longer resolves is dropped alone, and a crucible's amounts are clamped to its
    /// capacity (<see cref="CrucibleSaveCodec.Import"/>). Returns how many things were dropped.</summary>
    internal static int Restore(IReadOnlyList<StationSaveData.KilnData>? saved,
        Dictionary<(int X, int Y, int Z), KilnManager.KilnState> kilns)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key)
                || !SaveNames.TryResolve(data.Anchor, out var anchor)
                || data.Facing is < 0 or > 3 || data.Fuel < 0 || data.Fuel > KilnManager.ProfileOf(anchor).FuelCap
                || !float.IsFinite(data.FuelSeconds) || !float.IsFinite(data.BurnLeft)
                || !float.IsFinite(data.MeltLeft))
            {
                skipped++;
                continue;
            }
            var state = new KilnManager.KilnState
            {
                AnchorId = anchor,
                Profile = KilnManager.ProfileOf(anchor),
                Facing = data.Facing,
                Fuel = data.Fuel,
                FuelSeconds = data.FuelSeconds,
                LiquidMl = Math.Clamp(data.LiquidMl, 0, KilnManager.ProfileOf(anchor).LiquidCapMl),
                Lit = data.Lit,
                BurnLeft = data.BurnLeft,
                MeltLeft = data.MeltLeft,
            };
            if (data.Fuel > 0 || data.FuelItem != null)
            {
                if (SaveNames.TryResolve(data.FuelItem, out var fuel))
                    state.FuelItemId = fuel;
                else
                {
                    state.Fuel = 0;
                    skipped++;
                }
            }
            if (state.Profile.IsVessel)
            {
                // A smeltery is its own vessel: a crucible saved in one (an older alloy furnace) is not kept
                if (data.Crucible != null) skipped++;
                var dropped = new List<string>();
                state.Contents = CrucibleSaveCodec.Import(data.Contents, state.Profile.VesselMl, dropped);
                skipped += dropped.Count;
                if (data.Selected != null && SaveNames.TryResolveMaterial(data.Selected, out var selected))
                    state.SelectedMaterial = selected;
            }
            else if (data.Crucible != null)
            {
                if (SaveNames.TryResolve(data.Crucible, out var crucible))
                {
                    state.HasCrucible = true;
                    state.CrucibleItemId = crucible;
                    var dropped = new List<string>();
                    state.Contents = CrucibleSaveCodec.Import(data.Contents, KilnManager.CrucibleCapacityOf(state), dropped);
                    skipped += dropped.Count;
                }
                else
                {
                    skipped++;
                }
            }
            skipped += RestoreBake(state, data);
            // A save from before furnaces took parts never says: its smeltery keeps carburizing as it did
            state.Carburizer.Fitted = data.Retort ?? true;
            if (data.Carburize is { Length: 3 } carburize)
            {
                state.Carburizer.Blooms = carburize[0];
                state.Carburizer.Coke = carburize[1];
                state.Carburizer.Done = carburize[2];
                state.Carburizer.Progress = data.CarburizeProgress;
                state.Carburizer.Heat = data.CarburizeHeat;
                state.Carburizer.Clamp(state.Profile.Carburize);
            }
            kilns[key] = state;
        }
        return skipped;
    }

    /// <summary>Restores a saved bake chamber; an input or result that no longer resolves is dropped alone. Returns how
    /// many were dropped.</summary>
    private static int RestoreBake(KilnManager.KilnState state, StationSaveData.KilnData data)
    {
        var skipped = 0;
        var bake = state.Bake;
        if (data.BakeCount > 0 && SaveNames.TryResolve(data.BakeInput, out var input))
        {
            bake.InputId = input;
            bake.InputCount = data.BakeCount;
            bake.BakeLeft = data.BakeLeft;
        }
        else if (data.BakeCount > 0) skipped++;
        if (data.BakeResultCount > 0 && SaveNames.TryResolve(data.BakeResult, out var result))
        {
            bake.ResultId = result;
            bake.ResultCount = data.BakeResultCount;
        }
        else if (data.BakeResultCount > 0) skipped++;
        bake.Clamp(state.Profile.ChamberCap);
        return skipped;
    }

    /// <summary>Writes every tracked kiln (fuel, fire, crucible, melt and bake chamber), for the station
    /// broadcast (<see cref="StationNetCodec"/>).</summary>
    internal static void Write(PacketWriter writer, Dictionary<(int X, int Y, int Z), KilnManager.KilnState> kilns)
    {
        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftKilns = Math.Min(kilns.Count, StationNetCodec.MaxEntries);
        writer.Write(leftKilns);
        foreach (var ((x, y, z), state) in kilns)
        {
            if (leftKilns-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.AnchorId);
            writer.Write((byte)state.Facing);
            writer.Write((byte)state.Fuel);
            writer.WriteId(state.FuelItemId);
            writer.Write(state.FuelSeconds);
            writer.Write((ushort)state.LiquidMl);
            writer.Write(state.Lit);
            writer.Write(state.BurnLeft);
            writer.Write(state.HasCrucible);
            writer.WriteId(state.CrucibleItemId);
            StationNetCodec.WriteCrucible(writer, state.Contents);
            writer.Write(state.MeltLeft);
            writer.WriteMaterial(state.SelectedMaterial);
            writer.WriteId(state.Bake.InputId);
            writer.Write((byte)state.Bake.InputCount);
            writer.Write(state.Bake.BakeLeft);
            writer.WriteId(state.Bake.ResultId);
            writer.Write((ushort)Math.Min(state.Bake.ResultCount, ushort.MaxValue));
            writer.Write((byte)state.Carburizer.Blooms);
            writer.Write((byte)state.Carburizer.Coke);
            writer.Write((byte)state.Carburizer.Done);
            writer.Write(state.Carburizer.Progress);
            writer.Write(state.Carburizer.Heat);
            writer.Write(state.Carburizer.Fitted);
        }
    }

    /// <summary>Replaces <paramref name="kilns"/> with a snapshot written by <see cref="Write"/> (a client's mirror).</summary>
    internal static void Read(PacketReader reader, Dictionary<(int X, int Y, int Z), KilnManager.KilnState> kilns)
    {
        kilns.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var state = new KilnManager.KilnState
            {
                AnchorId = BlockTables.RequireAssigned(reader.ReadId()),
                Facing = reader.ReadByte(),
                Fuel = reader.ReadByte(),
                FuelItemId = BlockTables.RequireAssigned(reader.ReadId()),
                FuelSeconds = StationNetCodec.ReadFinite(reader),
                LiquidMl = reader.ReadUInt16(),
                Lit = reader.ReadBool(),
                BurnLeft = StationNetCodec.ReadFinite(reader),
                HasCrucible = reader.ReadBool(),
                CrucibleItemId = BlockTables.RequireAssigned(reader.ReadId()),
            };
            state.Contents = StationNetCodec.ReadCrucible(reader);
            BlockTables.RequireAssigned(state.Contents.PendingInputId);
            state.MeltLeft = StationNetCodec.ReadFinite(reader);
            state.SelectedMaterial = reader.ReadMaterial();
            state.Bake.InputId = BlockTables.RequireAssigned(reader.ReadId());
            state.Bake.InputCount = reader.ReadByte();
            state.Bake.BakeLeft = StationNetCodec.ReadFinite(reader);
            state.Bake.ResultId = BlockTables.RequireAssigned(reader.ReadId());
            state.Bake.ResultCount = reader.ReadUInt16();
            state.Carburizer.Blooms = reader.ReadByte();
            state.Carburizer.Coke = reader.ReadByte();
            state.Carburizer.Done = reader.ReadByte();
            state.Carburizer.Progress = StationNetCodec.ReadFinite(reader);
            state.Carburizer.Heat = StationNetCodec.ReadFinite(reader);
            state.Carburizer.Fitted = reader.ReadBool();
            state.Profile = KilnManager.ProfileOf(state.AnchorId);
            state.Bake.Clamp(state.Profile.ChamberCap);
            state.Carburizer.Clamp(state.Profile.Carburize);
            if (state.Facing > 3 || state.Fuel > state.Profile.FuelCap)
                throw new System.IO.InvalidDataException("kiln snapshot out of range");
            kilns[key] = state;
        }
    }
}
