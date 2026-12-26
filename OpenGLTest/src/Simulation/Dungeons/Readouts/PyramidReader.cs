using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>
/// A desert pyramid on the strip: the level and its mummies, whole while they lie in their sarcophagi or walk; in the
/// crypt also the treasury's seal and the pharaoh. The sarcophagi a player is not meant to know about count only once
/// their mummy has risen: those behind a false or plugged wall, in a sand trap, and the burial chamber's.
/// </summary>
internal sealed class PyramidReader(PyramidManager pyramids, Func<IReadOnlyList<CaveMob>> mobs) : IDungeonReader
{
    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        foreach (var record in pyramids.Records)
            if (record.Chamber.IsIndoors(eye)) return Of(record, eye, mobs(), last);
        return null;
    }

    /// <summary>The readout of <paramref name="record"/> for an eye inside it.</summary>
    internal static DungeonReadout? Of(PyramidRecord record, Vector3 eye, IReadOnlyList<CaveMob> mobs, DungeonReadout? last)
    {
        if (record.Conquered && last?.Theme != DungeonThemeKeys.Pyramid) return null;
        var level = LevelAt(record.Site.Layout, eye.Y - Camera.EyeHeight);
        var mummies = MummiesOn(record, level, mobs);
        if (level >= 0)
            return new DungeonReadout(DungeonThemeKeys.Pyramid,
                DungeonReadout.FloorName(level + 1, PyramidConfig.UpperLevels), mummies);
        return new DungeonReadout(DungeonThemeKeys.Pyramid, "Crypt", mummies,
            Door: record.Conquered ? DungeonDoor.Open : DungeonDoor.Locked,
            Boss: record.Conquered ? DungeonBoss.Slain
                : record.Pharaoh is not { } pharaoh ? DungeonBoss.None
                : pharaoh.IsSeated ? DungeonBoss.Sleeping : DungeonBoss.Awake);
    }

    /// <summary>The level feet at height <paramref name="feetY"/> stand on, that of the highest floor under them: on a
    /// stair it stays the lower one's until the upper is reached.</summary>
    internal static int LevelAt(PyramidLayout layout, float feetY)
    {
        PyramidRoom? under = null;
        var lowest = layout.Rooms[0];
        foreach (var room in layout.Rooms)
        {
            if (room.FloorY < lowest.FloorY) lowest = room;
            if (room.FloorY < feetY && (under == null || room.FloorY > under.FloorY)) under = room;
        }
        return (under ?? lowest).Level;
    }

    /// <summary>The mummies of a level: every one that rose, and every one still lying where a player may know it lies.</summary>
    internal static DungeonRow MummiesOn(PyramidRecord record, int level, IReadOnlyList<CaveMob> mobs)
    {
        var layout = record.Site.Layout;
        var sarcophagi = record.Site.Features.Sarcophagi;
        var known = KnownRooms(layout);
        int total = 0, left = 0, unbound = 0;
        for (var i = 0; i < sarcophagi.Count; i++)
        {
            var room = layout.Rooms[sarcophagi[i].Room];
            if (room.Level != level) continue;
            if (record.Risen.Contains(i))
            {
                total++;
                if (record.RisenBeforeLoad.Contains(i)) unbound++;
            }
            else if (known[room.Index] && !sarcophagi[i].InChamber && room.Kind != PyramidRoomKind.SandTrap)
            {
                total++;
                left++;
            }
        }

        // A walking mummy counts for the sarcophagus it rose from, wherever it went; one a save brought back no longer
        // knows its own and counts for the level it is on
        var strays = 0;
        foreach (var mob in mobs)
        {
            if (mob is not Mummy { IsDying: false, IsDead: false } mummy) continue;
            if (record.Mummies.TryGetValue(mummy, out var home))
            {
                if (layout.Rooms[sarcophagi[home].Room].Level == level) left++;
            }
            else if (record.Chamber.IsIndoors(mummy.Position) && LevelAt(layout, mummy.Position.Y) == level) strays++;
        }
        return DungeonRow.WithLeft(DungeonPiece.Mummy, left + Math.Min(strays, unbound), total);
    }

    // The rooms a body can walk to from the entrance without finding a hidden way
    private static bool[] KnownRooms(PyramidLayout layout)
    {
        var known = new bool[layout.Rooms.Count];
        known[layout.EntryRoom.Index] = true;
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var link in layout.Links)
            {
                if (link.Kind is not (PyramidLinkKind.Door or PyramidLinkKind.Stair) || known[link.A] == known[link.B]) continue;
                known[link.A] = known[link.B] = grew = true;
            }
        }
        return known;
    }
}
