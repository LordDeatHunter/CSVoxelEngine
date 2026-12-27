using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of one of a pharaoh's marks (<see cref="PharaohMark"/>): a <see cref="NetEntityKind.PharaohMark"/> entry in
/// the shared layout (<see cref="NetBossMark"/>), its sizes the mark's inner and outer size and bend, its second span its run.
/// </summary>
public static class NetPharaohMark
{
    /// <summary>The entry of <paramref name="mark"/>, a mark of the pharaoh with network id <paramref name="bossId"/>.</summary>
    public static NetEntity Pack(int bossId, in PharaohMark mark) =>
        NetBossMark.Pack(NetEntityKind.PharaohMark, bossId, mark.Id, (int)mark.Kind, mark.Origin, mark.Yaw,
            new Vector3(mark.Inner, mark.Outer, mark.Bend), mark.Total, mark.Left, mark.Run);

    /// <summary>The mark an entry written by <see cref="Pack"/> carries; a kind this build does not know reads as a plain
    /// disc.</summary>
    public static PharaohMark Unpack(in NetEntity entry)
    {
        var (total, left, run) = NetBossMark.TimesOf(entry);
        return new PharaohMark(NetBossMark.IdOf(entry), NetBossMark.KindOf(entry, PharaohMarkKind.Spin), entry.Position, entry.Yaw,
            entry.Velocity.X, entry.Velocity.Y, entry.Velocity.Z, total, left, run);
    }
}
