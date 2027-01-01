using System;
using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What merely being in a garden's room does, on the authoritative side: a quiet room is finished by whoever walks in, and a
/// floating key goes to its floor's ring when somebody comes up to it. Main thread only.
/// </summary>
internal sealed class GardenRooms(Action<GardenShow> show)
{
    internal void Update(GardenRecord record, IReadOnlyList<IMobTarget> targets)
    {
        var (site, progress) = (record.Site, record.Progress);
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead) continue;
            var eye = target.Eye;
            var (x, y, z) = eye.BlockCell();
            if (site.SpaceAt(x, y, z) is not { Kind: GardenSpaceKind.Room } room) continue;
            if (room.Purpose == GardenRoomPurpose.Rest) progress.FinishRoom(room.Index);
            if (progress.IsKeyWaiting(room.Index) && GardenKeys.InReach(GardenKeys.SpotOf(site, room), eye))
                TakeKey(record, room.Index, target.PlayerId);
        }
    }

    /// <summary>Puts the key waiting in the room on its floor's ring and shows <paramref name="player"/> taking it; false
    /// when none waits.</summary>
    internal bool TakeKey(GardenRecord record, int room, int player)
    {
        // Shown first: taking the key of a key room finishes it, which shows after
        if (!record.Progress.IsKeyWaiting(room)) return false;
        show(new GardenShow(GardenShowKind.KeyTaken, record.Key, room, player));
        return record.Progress.TryTakeKey(room);
    }
}
