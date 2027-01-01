using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Networking;

/// <summary>The wire forms of the machine screen's messages (GL-free): a client's <see cref="NetMessage.MachineWatch"/>
/// (whether a screen is open, and the machine's cell) and the server's <see cref="NetMessage.MachineReport"/>.</summary>
public static class MachineReportCodec
{
    public static void WriteWatch(PacketWriter writer, (int X, int Y, int Z)? cell)
    {
        writer.Write(cell != null);
        if (cell is var (x, y, z)) StationNetCodec.WriteCell(writer, x, y, z);
    }

    public static (int X, int Y, int Z)? ReadWatch(PacketReader reader) =>
        reader.ReadBool() ? StationNetCodec.ReadCell(reader) : null;

    public static void Write(PacketWriter writer, MachineReport report)
    {
        StationNetCodec.WriteCell(writer, report.Cell.X, report.Cell.Y, report.Cell.Z);
        writer.Write((byte)report.Status.Wait);
        writer.WriteId(report.Status.ItemId);
        writer.Write(report.Status.Count);
        foreach (var side in report.Sides)
        {
            writer.Write(side.SlotCount);
            writer.Write(side.Slots.Count);
            foreach (var (id, count) in side.Slots)
            {
                writer.WriteId(id);
                writer.Write(count);
            }
        }
    }

    public static MachineReport Read(PacketReader reader)
    {
        var cell = StationNetCodec.ReadCell(reader);
        var wait = (MachineWait)reader.ReadByte();
        if (!Enum.IsDefined(wait)) throw new InvalidDataException($"unknown machine wait {wait}");
        var status = new MachineStatus(wait, BlockTables.RequireAssigned(reader.ReadId()), reader.ReadInt());
        var sides = new SideStock[SideRoles.Faces.Length];
        for (var face = 0; face < sides.Length; face++)
        {
            var slotCount = reader.ReadInt();
            var filled = reader.ReadInt();
            if (slotCount is < 0 or > SideStock.MaxSlots || filled < 0 || filled > slotCount)
                throw new InvalidDataException($"machine side with {filled} of {slotCount} slots");
            var slots = new List<(ushort Id, int Count)>(filled);
            for (var i = 0; i < filled; i++) slots.Add((BlockTables.RequireAssigned(reader.ReadId()), reader.ReadInt()));
            sides[face] = new SideStock(slotCount, slots);
        }
        return new MachineReport(cell, status, sides);
    }
}
