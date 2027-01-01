using System;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A battle tower on the strip: the floor of all and its skeletons, the ones still in their bone piles counted as
/// alive, with the door to the next floor; on the roof the Skeleton King. Silent once the tower comes down.</summary>
internal sealed class TowerReader(TowerManager towers) : IDungeonReader
{
    // Feet on a slab may round to just under its top, which is the floor below
    private const float StandingSlack = 0.05f;

    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        var (x, _, z) = eye.BlockCell();
        return towers.RecordAt(x, z) is { } record ? Of(record, eye, last) : null;
    }

    /// <summary>The readout of <paramref name="record"/> for an eye, or null outside its walls.</summary>
    internal static DungeonReadout? Of(TowerRecord record, Vector3 eye, DungeonReadout? last)
    {
        if (record.Collapse != null || (record.BossDefeated && last?.Theme != DungeonThemeKeys.Tower)) return null;
        var feet = MathUtils.FloorToInt(eye.Y - Camera.EyeHeight + StandingSlack);
        if (!Holds(record, eye, feet)) return null;

        if (feet > record.Floors[^1].TopY)
            return new DungeonReadout(DungeonThemeKeys.Tower, "Roof", Boss: record.AltarState switch
            {
                TowerAltarState.Dormant => DungeonBoss.Sleeping,
                TowerAltarState.Ritual => DungeonBoss.Stirring,
                TowerAltarState.Awake => DungeonBoss.Awake,
                _ => DungeonBoss.Slain,
            });
        var floor = record.Floors[record.FloorOf(feet)];
        return new DungeonReadout(DungeonThemeKeys.Tower,
            DungeonReadout.FloorName(floor.Floor + 1, record.Floors.Length),
            DungeonRow.WithLeft(DungeonPiece.Skeleton, floor.PilesLeft + floor.Alive, floor.Piles.Length),
            Door: floor.DoorOpen ? DungeonDoor.Open : DungeonDoor.Locked);
    }

    // Within the outer wall (the apron round its foot is outside), from the ground slab to the forcefield's top
    private static bool Holds(TowerRecord record, Vector3 eye, int feet)
    {
        var radius = record.OuterRadius - WorldGenerationConfig.TowerApronDepth + 0.5f;
        var dx = eye.X - (record.CenterX + 0.5f);
        var dz = eye.Z - (record.CenterZ + 0.5f);
        var top = Math.Max(record.Site?.TopY ?? 0, record.Floors[^1].TopY + WorldGenerationConfig.TowerFloorHeight);
        return dx * dx + dz * dz <= radius * radius && feet >= record.Floors[0].BottomY && feet <= top;
    }
}
