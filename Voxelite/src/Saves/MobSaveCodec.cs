using VoxelEngine.Entities;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Saves;

/// <summary>
/// Serializes a live <see cref="Mob"/> into its <see cref="EntitySaveData"/> form. Extracted
/// from <see cref="World"/> so the per-kind fields (a goblin's ammo, a slime's size, a skeleton's tower floor and
/// outfit, a Skeleton King's tower, a day mummy's leave, a garden mob's hiding and face) are a pure function of the mob, not a detail of the world's save loop.
/// </summary>
internal static class MobSaveCodec
{
    /// <summary>The save form of <paramref name="mob"/>. A skeleton's <paramref name="floor"/> fills both the tower cell and
    /// the floor; without one, <paramref name="tower"/> (a Skeleton King's tower) fills the tower cell alone.</summary>
    public static EntitySaveData.MobData Capture(Mob mob, int? ammo, int? size = null, int? torches = null, int? tier = null,
        TowerFloorRef? floor = null, (int CellX, int CellZ)? tower = null, int? outfit = null) => new()
    {
        Type = mob.Type.Name,
        Position = [mob.Position.X, mob.Position.Y, mob.Position.Z],
        Health = mob.Health,
        Facing = mob.Facing,
        Velocity = [mob.Velocity.X, mob.Velocity.Y, mob.Velocity.Z],
        Ammo = ammo,
        Size = size,
        Torches = torches,
        Tier = tier,
        TowerCell = floor is { } f ? [f.CellX, f.CellZ] : tower is { } t ? [t.CellX, t.CellZ] : null,
        TowerFloor = floor?.Floor,
        Outfit = outfit is > 0 ? outfit : null,
        Danger = mob.DangerTier > 0 || mob.IsChampion ? RegionDanger.Pack(mob.DangerTier, mob.IsChampion, mob.Trait) : null,
        Tame = mob is Animal { Bond: { } bond }
            ? new EntitySaveData.TameData
            {
                Owner = bond.Owner, Saddled = bond.Saddled, Saddles = bond.Saddles, Stay = bond.Staying,
                Chests = bond.Chests is { } chests ? ChestSaveCodec.Export(0, 0, 0, chests) : null,
            }
            : null,
        Milk = mob is Animal { Milk: { IsFull: false } milk } ? milk.LeftMl : null,
        Dps = mob is TrainingDummy { Meter.Dps: > 0f } dummy ? dummy.Meter.Dps : null,
        Habit = (mob as Animal)?.SavedHabit,
        DayLeave = mob is Mummy { DayLeave: > 0f } mummy ? mummy.DayLeave : null,
        Garden = mob is GardenMob { State: var state }
            ? new EntitySaveData.GardenData
            {
                Dormant = state.Dormant, Face = (int)state.Face, Harry = state.Harry, HomeHeight = state.HomeHeight,
            }
            : null,
    };

    /// <summary>The state a saved Lost Garden mob comes back in; awake on a floor without one.</summary>
    public static GardenMobState GardenStateOf(EntitySaveData.GardenData? saved) => saved == null
        ? default
        : new GardenMobState(saved.Dormant, GardenFaces.FromNumber(saved.Face), saved.Harry, saved.HomeHeight);
}
