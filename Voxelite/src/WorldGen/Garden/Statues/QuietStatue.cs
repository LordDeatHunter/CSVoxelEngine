using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// The one statue of a quiet room, watching its doorway. It is stood before any puzzle is furnished, clear of what the
/// room has already: its bench, its flowers, and the crumbs and the patch before a hidden nook. The murals hung later keep
/// clear of it in turn (<see cref="GardenHintPlacer"/>).
/// </summary>
internal static class QuietStatue
{
    // How high over the floor it looks for whoever comes in
    private const float DoorGazeHeight = 1.6f;

    private const ulong RestSalt = 0x475354UL;

    /// <summary>Stands the statue of <paramref name="room"/>; a room with no place for it goes without.</summary>
    internal static void Stand(GardenSketch sketch, GardenSpace room)
    {
        var (site, layout) = (sketch.Site, sketch.Layout);
        var hash = SplitMix64.Mix(site.Hash + RestSalt + (ulong)room.Index);
        if (StatueRow.TryFind(layout, room, 1, hash, IsOpen) is not var (columns, yaw)) return;
        var (u, v) = columns[0];
        var (doorU, doorV) = layout.LinksOf(room.Index).First().ColumnAt(0, 0);
        var (headYaw, headPitch) = StatueBody.LookAt(new Vector3(u, room.FloorY + 1, v), yaw,
            new Vector3(doorU, room.FloorY + 1 + DoorGazeHeight, doorV));
        sketch.Stand(new GardenStatueSpot(u, v, room.FloorY + 1, yaw,
            MathUtils.Clamp(headYaw, -StatueBody.MaxHeadYaw, StatueBody.MaxHeadYaw), headPitch));

        bool IsOpen(int atU, int atV) =>
            !sketch.IsTaken(new GardenCell(atU, room.FloorY + 1, atV)) && !GardenRoomPieces.TryCell(site, room, atU, atV, out _)
            && layout.NookOf(room.Index)?.IsBeforePatch(atU, atV) != true;
    }
}
