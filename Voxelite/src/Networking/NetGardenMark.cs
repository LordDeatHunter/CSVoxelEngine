using System.Numerics;
using VoxelEngine.Entities.GardenMobs;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of one of a garden boss's ground marks (<see cref="GardenMark"/>): a
/// <see cref="NetEntityKind.GardenMark"/> entry in the shared layout (<see cref="NetBossMark"/>), its sizes the mark's inner
/// and outer size and half angle, its second span its run.
/// </summary>
public static class NetGardenMark
{
    /// <summary>The entry of <paramref name="mark"/>, a mark of the boss with network id <paramref name="bossId"/>.</summary>
    public static NetEntity Pack(int bossId, in GardenMark mark) =>
        NetBossMark.Pack(NetEntityKind.GardenMark, bossId, mark.Id, (int)mark.Kind, mark.Origin, mark.Yaw,
            new Vector3(mark.Inner, mark.Outer, mark.HalfAngle), mark.Total, mark.Left, mark.Run);

    /// <summary>The mark an entry written by <see cref="Pack"/> carries; a kind this build does not know reads as a plain
    /// disc.</summary>
    public static GardenMark Unpack(in NetEntity entry)
    {
        var (total, left, run) = NetBossMark.TimesOf(entry);
        return new GardenMark(NetBossMark.IdOf(entry), NetBossMark.KindOf(entry, GardenMarkKind.Slam), entry.Position, entry.Yaw,
            entry.Velocity.X, entry.Velocity.Y, entry.Velocity.Z, total, left, run);
    }
}
