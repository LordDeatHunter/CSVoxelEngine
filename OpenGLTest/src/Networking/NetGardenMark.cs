using System;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of one of a garden boss's ground marks (<see cref="GardenMark"/>): a
/// <see cref="NetEntityKind.GardenMark"/> entry sharing its boss's id, right after the boss's own entry.
/// <see cref="NetEntity.Position"/> is the mark's origin and <see cref="NetEntity.Yaw"/> its bearing,
/// <see cref="NetEntity.Velocity"/> its inner and outer size and half angle, <see cref="NetEntity.Health"/> the
/// milliseconds it still has to go, <see cref="NetEntity.Ammo"/> its whole time in the low 16 bits and its run in the high
/// 16 (both in milliseconds), and <see cref="NetEntity.ItemId"/> its id in the low 12 bits under its kind. GL-free and
/// content-free.
/// </summary>
public static class NetGardenMark
{
    private const int IdBits = 12;
    private const int IdMask = (1 << IdBits) - 1;

    /// <summary>The entry of <paramref name="mark"/>, a mark of the boss with network id <paramref name="bossId"/>.</summary>
    public static NetEntity Pack(int bossId, in GardenMark mark) =>
        new(NetEntityKind.GardenMark, bossId, mark.Origin, mark.Yaw, Millis(mark.Left),
            Millis(mark.Total) | (Millis(mark.Run) << 16), (ushort)((mark.Id & IdMask) | ((int)mark.Kind << IdBits)),
            new Vector3(mark.Inner, mark.Outer, mark.HalfAngle));

    /// <summary>The mark an entry written by <see cref="Pack"/> carries; a kind this build does not know reads as a plain
    /// disc.</summary>
    public static GardenMark Unpack(in NetEntity entry)
    {
        var kind = (GardenMarkKind)(entry.ItemId >> IdBits);
        if (!Enum.IsDefined(kind)) kind = GardenMarkKind.Slam;
        return new GardenMark(entry.ItemId & IdMask, kind, entry.Position, entry.Yaw, entry.Velocity.X, entry.Velocity.Y,
            entry.Velocity.Z, (entry.Ammo & 0xFFFF) / 1000f, Math.Max(0, entry.Health) / 1000f,
            ((entry.Ammo >> 16) & 0xFFFF) / 1000f);
    }

    private static int Millis(float seconds) => Math.Clamp((int)MathF.Round(seconds * 1000f), 0, 0xFFFF);
}
