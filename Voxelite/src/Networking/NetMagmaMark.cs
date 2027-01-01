using System.Numerics;
using VoxelEngine.Entities.CaveMobs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of one of a Magma Elemental's ground marks (<see cref="MagmaMark"/>): a
/// <see cref="NetEntityKind.MagmaMark"/> entry in the shared layout (<see cref="NetBossMark"/>), its sizes the mark's inner
/// and outer size and half angle, its second span its fill time.
/// </summary>
public static class NetMagmaMark
{
    /// <summary>The entry of <paramref name="mark"/>, a mark of the boss with network id <paramref name="bossId"/>.</summary>
    public static NetEntity Pack(int bossId, in MagmaMark mark) =>
        NetBossMark.Pack(NetEntityKind.MagmaMark, bossId, mark.Id, (int)mark.Kind, mark.Origin, mark.Yaw,
            new Vector3(mark.Inner, mark.Outer, mark.HalfAngle), mark.Total, mark.Left, mark.Fill);

    /// <summary>The mark an entry written by <see cref="Pack"/> carries; a kind this build does not know reads as a
    /// surfacing ring, which strikes nothing.</summary>
    public static MagmaMark Unpack(in NetEntity entry)
    {
        var (total, left, fill) = NetBossMark.TimesOf(entry);
        return new MagmaMark(NetBossMark.IdOf(entry), NetBossMark.KindOf(entry, MagmaMarkKind.Surfacing), entry.Position, entry.Yaw,
            entry.Velocity.X, entry.Velocity.Y, entry.Velocity.Z, total, left, fill);
    }
}
