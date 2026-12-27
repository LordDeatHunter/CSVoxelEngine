using System;
using System.Numerics;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form every boss's ground mark shares: an entry sharing its boss's id, right after the boss's own.
/// <see cref="NetEntity.Position"/> is the mark's origin and <see cref="NetEntity.Yaw"/> its bearing,
/// <see cref="NetEntity.Velocity"/> its three sizes, <see cref="NetEntity.Health"/> the milliseconds it still has to go,
/// <see cref="NetEntity.Ammo"/> its whole time in the low 16 bits and a second span (its run, or its fill) in the high 16,
/// both in milliseconds, and <see cref="NetEntity.ItemId"/> its number in the low 12 bits under its kind. GL-free and
/// content-free.
/// </summary>
internal static class NetBossMark
{
    private const int IdBits = 12;
    private const int IdMask = (1 << IdBits) - 1;

    /// <summary>The entry of mark <paramref name="id"/> of <paramref name="kind"/>, of the boss with network id
    /// <paramref name="bossId"/>.</summary>
    public static NetEntity Pack(NetEntityKind entry, int bossId, int id, int kind, Vector3 origin, float yaw, Vector3 sizes,
        float total, float left, float span) =>
        new(entry, bossId, origin, yaw, Millis(left), Millis(total) | (Millis(span) << 16),
            (ushort)((id & IdMask) | (kind << IdBits)), sizes);

    /// <summary>The mark's number.</summary>
    public static int IdOf(in NetEntity entry) => entry.ItemId & IdMask;

    /// <summary>The mark's kind, or <paramref name="unknown"/> for one this build does not know.</summary>
    public static TKind KindOf<TKind>(in NetEntity entry, TKind unknown) where TKind : struct, Enum
    {
        var kind = (TKind)Enum.ToObject(typeof(TKind), entry.ItemId >> IdBits);
        return Enum.IsDefined(kind) ? kind : unknown;
    }

    /// <summary>The mark's whole time, what is left of it, and its second span, in seconds.</summary>
    public static (float Total, float Left, float Span) TimesOf(in NetEntity entry) =>
        ((entry.Ammo & 0xFFFF) / 1000f, Math.Max(0, entry.Health) / 1000f, ((entry.Ammo >> 16) & 0xFFFF) / 1000f);

    private static int Millis(float seconds) => Math.Clamp((int)MathF.Round(seconds * 1000f), 0, 0xFFFF);
}
