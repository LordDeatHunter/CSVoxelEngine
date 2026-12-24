using System;
using System.Numerics;
using VoxelEngine.Entities.SkyMobs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of a galeraptor's ground mark (<see cref="RaptorMark"/>): a <see cref="NetEntityKind.RaptorMark"/>
/// entry sharing its raptor's id, right after the raptor's own entry (at most one each).
/// <see cref="NetEntity.Position"/> is the mark's origin, <see cref="NetEntity.Velocity"/> its heading scaled by its
/// length, <see cref="NetEntity.Health"/> the milliseconds it still has to run, <see cref="NetEntity.Ammo"/> its
/// whole run in milliseconds and <see cref="NetEntity.ItemId"/> its kind. GL-free and content-free.
/// </summary>
public static class NetRaptorMark
{
    /// <summary>The entry of <paramref name="mark"/>, the mark of the raptor with network id <paramref name="raptorId"/>.</summary>
    public static NetEntity Pack(int raptorId, in RaptorMark mark) =>
        new(NetEntityKind.RaptorMark, raptorId, mark.Origin, 0f, Millis(mark.Left), Millis(mark.Total),
            (ushort)mark.Kind, mark.Forward * mark.Length);

    /// <summary>The mark an entry written by <see cref="Pack"/> carries; a kind this build does not know reads as a
    /// boulder's disc.</summary>
    public static RaptorMark Unpack(in NetEntity entry)
    {
        var kind = Enum.IsDefined((RaptorMarkKind)entry.ItemId) && entry.ItemId <= byte.MaxValue
            ? (RaptorMarkKind)entry.ItemId
            : RaptorMarkKind.Boulder;
        var length = entry.Velocity.Length();
        var forward = length > 1e-5f ? entry.Velocity / length : Vector3.UnitX;
        return new RaptorMark(kind, entry.Position, forward, length, Math.Max(0, entry.Ammo) / 1000f,
            Math.Max(0, entry.Health) / 1000f);
    }

    private static int Millis(float seconds) => Math.Clamp((int)MathF.Round(seconds * 1000f), 0, 0xFFFF);
}
