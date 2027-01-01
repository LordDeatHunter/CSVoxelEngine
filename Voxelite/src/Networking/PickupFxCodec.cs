using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Juice;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.PickupFx"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per
/// pickup <c>(id item, byte rarity, Vector3 position)</c>. The reader refuses, as <see cref="InvalidDataException"/>,
/// a count past <see cref="NetworkConfig.NetPickupFxPerBroadcast"/>, an unknown rarity and a position that is not
/// finite.
/// </summary>
public static class PickupFxCodec
{
    public static void Write(PacketWriter writer, IReadOnlyList<PickupFx> pickups)
    {
        writer.Write(pickups.Count);
        foreach (var fx in pickups)
        {
            writer.WriteId(fx.ItemId);
            writer.Write((byte)fx.Rarity);
            writer.Write(fx.Position);
        }
    }

    /// <summary>Reads a frame's pickups into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<PickupFx> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > NetworkConfig.NetPickupFxPerBroadcast)
            throw new InvalidDataException($"pickup frame of {count} pickups");
        for (var i = 0; i < count; i++)
        {
            var item = reader.ReadId();
            var rarity = reader.ReadByte();
            if (rarity > (byte)Rarity.Legendary)
                throw new InvalidDataException($"pickup of unknown rarity {rarity}");
            var position = reader.ReadVector3();
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                throw new InvalidDataException("pickup at a non-finite position");
            into.Add(new PickupFx(item, (Rarity)rarity, position));
        }
    }

    /// <summary>The pickups of <paramref name="queued"/> a player at <paramref name="viewer"/> should see: those
    /// within <see cref="NetworkConfig.NetPickupFxRangeBlocks"/>.</summary>
    public static void SelectFor(IReadOnlyList<PickupFx> queued, Vector3 viewer, List<PickupFx> into)
    {
        into.Clear();
        const float reach = NetworkConfig.NetPickupFxRangeBlocks * NetworkConfig.NetPickupFxRangeBlocks;
        foreach (var fx in queued)
            if (Vector3.DistanceSquared(viewer, fx.Position) < reach)
                into.Add(fx);
    }
}
