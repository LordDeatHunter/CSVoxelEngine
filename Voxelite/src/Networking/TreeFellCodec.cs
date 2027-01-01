using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.TreeFelled"/> frame, the only writer and reader of its fields: <c>(Vector3 pivot,
/// Vector3 away, int count)</c>, then per felled block <c>(short dx, short dy, short dz, id, byte state)</c> relative to
/// the pivot's cell. A client rebuilds the fall from it as a cosmetic <see cref="TopplingTree"/> (no drops, no strikes):
/// the cells it took arrive as <see cref="NetMessage.BlockChanges"/> just before, and the server's loot as drops.
/// The reader refuses a count past <see cref="SimulationConfig.TreeFellTotalCap"/> and a non-finite vector as
/// <see cref="InvalidDataException"/>, and checks every id against the client's content.
/// </summary>
public static class TreeFellCodec
{
    public static void Write(PacketWriter writer, in TreeFell fell)
    {
        writer.Write(fell.Pivot);
        writer.Write(fell.Away);
        var origin = fell.Pivot.Floor();
        writer.Write(fell.Blocks.Count);
        foreach (var block in fell.Blocks)
        {
            var offset = block.Cell - origin;
            writer.Write((ushort)(short)offset.X);
            writer.Write((ushort)(short)offset.Y);
            writer.Write((ushort)(short)offset.Z);
            writer.WriteId(block.Id);
            writer.Write(block.State);
        }
    }

    public static TreeFell Read(PacketReader reader)
    {
        var pivot = reader.ReadVector3();
        var away = reader.ReadVector3();
        if (!IsFinite(pivot) || !IsFinite(away))
            throw new InvalidDataException("tree fell at a non-finite position");
        var count = reader.ReadInt();
        if (count < 0 || count > SimulationConfig.TreeFellTotalCap)
            throw new InvalidDataException($"tree fell of {count} blocks");
        var origin = pivot.Floor();
        var blocks = new List<TopplingTree.FellBlock>(count);
        for (var i = 0; i < count; i++)
        {
            var dx = (short)reader.ReadUInt16();
            var dy = (short)reader.ReadUInt16();
            var dz = (short)reader.ReadUInt16();
            var id = BlockTables.RequireAssigned(reader.ReadId());
            var state = reader.ReadByte();
            blocks.Add(new TopplingTree.FellBlock(origin + new Vector3(dx, dy, dz), id, state));
        }
        return new TreeFell(pivot, away, blocks);
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
