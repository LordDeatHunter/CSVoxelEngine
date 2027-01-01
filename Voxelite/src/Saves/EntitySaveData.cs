using System;
using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;

namespace VoxelEngine.Saves;

/// <summary>
/// The JSON shape of a world's <c>entities.json</c> (<see cref="EntitySaveCodec"/>): the live
/// mobs, the item drops lying in the world and the primed blocks and falling blocks in flight when it was saved (a
/// player's throw in flight and a felled tree's loot travel as drops, see <see cref="InFlightSaves"/>). Every field is optional, so an
/// older or hand-edited file degrades field by field instead of failing the load; vectors travel
/// as <c>float[3]</c>.
/// <para>
/// Content is referenced by name, never by numeric id: a mob by its <see cref="EntityType.Name"/>,
/// a drop by its <see cref="SaveNames"/> name (<c>block/...</c> or <c>item/...</c>). Whoever
/// restores the data drops an entry whose name no longer resolves.
/// </para>
/// </summary>
public sealed class EntitySaveData
{
    public List<MobData>? Mobs { get; set; }
    public List<DropData>? Drops { get; set; }
    public List<PrimedBlockData>? PrimedBlocks { get; set; }
    public List<FallingBlockData>? FallingBlocks { get; set; }

    /// <summary>The boars players killed since a dire boar last died (<see cref="Simulation.MinibossOdds"/>); null for none,
    /// and in a save from before they were counted.</summary>
    public int? BoarKills { get; set; }

    /// <summary>The dinosaurs players killed since a T-rex last came (<see cref="Simulation.MinibossOdds"/>); null for none, and
    /// in a save from before they were counted.</summary>
    public int? DinosaurKills { get; set; }

    /// <summary>One primed block mid-fuse: it resumes burning where it was.</summary>
    public sealed class PrimedBlockData
    {
        /// <summary>A <see cref="SaveNames"/> name of the block that primed.</summary>
        public string? Block { get; set; }

        public float[]? Position { get; set; }
        public float[]? Velocity { get; set; }

        /// <summary>The whole fuse and the seconds left on it.</summary>
        public float? Fuse { get; set; }
        public float? FuseLeft { get; set; }

        /// <summary>How far its blast reaches and what it deals at the center; null for what the block itself says.</summary>
        public float? Radius { get; set; }
        public int? Damage { get; set; }
    }

    /// <summary>One block falling (or sliding) as a cube: it resumes its fall and lands as a block.</summary>
    public sealed class FallingBlockData
    {
        /// <summary>A <see cref="SaveNames"/> name of the block that toppled.</summary>
        public string? Block { get; set; }

        /// <summary>The cube's center.</summary>
        public float[]? Position { get; set; }
        public float[]? Velocity { get; set; }
    }

    /// <summary>One live mob. AI timers are not recorded: they restart on load.</summary>
    public sealed class MobData
    {
        /// <summary><see cref="EntityType.Name"/>, e.g. the entity JSON's file name.</summary>
        public string? Type { get; set; }

        /// <summary>The body center (<see cref="Mob.Position"/>), not the feet.</summary>
        public float[]? Position { get; set; }

        public int? Health { get; set; }

        /// <summary>Yaw in radians (<see cref="Mob.Facing"/>).</summary>
        public float? Facing { get; set; }

        public float[]? Velocity { get; set; }

        /// <summary>Flint still carried; only meaningful for a goblin.</summary>
        public int? Ammo { get; set; }

        /// <summary>The body size (<see cref="Slime.Size"/>); only meaningful for a slime. Absent,
        /// as in a file saved before slimes had sizes, restores the smallest size.</summary>
        public int? Size { get; set; }

        /// <summary>Torches still carried (<see cref="Goblin.Torches"/>); only meaningful for a
        /// goblin. Absent, as in a file saved before goblins carried torches, restores none.</summary>
        public int? Torches { get; set; }

        /// <summary>The regional danger tier and elite trait (<see cref="Entities.RegionDanger.Pack"/>), absent for a mob
        /// the ladder never touched.</summary>
        public int? Danger { get; set; }

        /// <summary>The depth tier of a cave mob or the zone tier of a sky mob, fixed where it spawned. Absent restores a
        /// cave mob's tier 0 and reads a sky mob's where it stands. Saved explicitly because, unlike a hell mob's layer, it
        /// cannot be read back from the position.</summary>
        public int? Tier { get; set; }

        /// <summary>The placement cell (cellX, cellZ) of the tower whose floor lock this skeleton counts toward
        /// (<see cref="Skeleton.Floor"/>), or the tower a Skeleton King is bound to (<see cref="SkeletonKingHome.Tower"/>,
        /// with no <see cref="TowerFloor"/>); absent for an unbound mob.</summary>
        public int[]? TowerCell { get; set; }

        /// <summary>The tower floor whose lock this skeleton counts toward, with <see cref="TowerCell"/>; absent
        /// for an unbound mob.</summary>
        public int? TowerFloor { get; set; }

        /// <summary>A skeleton's outfit code (<see cref="SkeletonOutfit.Code"/>); absent, as in a file saved before
        /// skeletons wore armor, restores bare bones. Its role is its <see cref="Type"/>.</summary>
        public int? Outfit { get; set; }

        /// <summary>A tamed animal's bond (<see cref="Entities.Taming.TameBond"/>): its owner, saddle and stay; absent for a
        /// wild mob. Its ride is not saved.</summary>
        public TameData? Tame { get; set; }

        /// <summary>The milk an animal has left, in milliliters (<see cref="Entities.Milking.MilkStore.LeftMl"/>); absent for
        /// one that is full and for every kind that gives none.</summary>
        public float? Milk { get; set; }

        /// <summary>The number a training dummy's sign holds (<see cref="Entities.Dummies.DamageMeter.Dps"/>); absent for
        /// every other kind and for one never struck.</summary>
        public float? Dps { get; set; }

        /// <summary>The seconds a mummy that rose from the sand by day may still stay out before it sinks
        /// (<see cref="Entities.PyramidMobs.Mummy.DayLeave"/>); absent for every other mob, and for a mummy with none
        /// left, which the day takes at once.</summary>
        public float? DayLeave { get; set; }

        /// <summary>The number a wild animal's species keeps (<see cref="Entities.Wildlife.Animal.SavedHabit"/>); absent for
        /// one with nothing to tell and for every other mob.</summary>
        public int? Habit { get; set; }

        /// <summary>How a Lost Garden mob was placed (<see cref="Entities.GardenMobs.GardenMobState"/>); absent for every
        /// other mob.</summary>
        public GardenData? Garden { get; set; }
    }

    /// <summary>What a Lost Garden mob keeps across a save.</summary>
    public sealed class GardenData
    {
        /// <summary>Whether it still hides.</summary>
        public bool Dormant { get; set; }

        /// <summary>The <see cref="Entities.GardenMobs.GardenFace"/> a bloom grows from, by number.</summary>
        public int Face { get; set; }

        /// <summary>Whether a boar goes for the farthest or the shooting player.</summary>
        public bool Harry { get; set; }

        /// <summary>The body-center height a drift spore keeps to; absent for every other kind.</summary>
        public float? HomeHeight { get; set; }
    }

    /// <summary>What a tamed animal keeps across a save.</summary>
    public sealed class TameData
    {
        /// <summary>The owner's player name; empty for a pet tamed in a singleplayer world.</summary>
        public string? Owner { get; set; }

        /// <summary>Whether it wears a saddle: what a save from before two-seat mounts records (one saddle).</summary>
        public bool Saddled { get; set; }

        /// <summary>How many saddles it wears (more than one only from the days when each seat took its own); absent in a
        /// save from before two-seat mounts, which <see cref="Saddled"/> stands for.</summary>
        public int? Saddles { get; set; }

        public bool Stay { get; set; }

        /// <summary>The chests it carries with what they hold (their cell unused); absent for one that carries none.</summary>
        public StationSaveData.ChestData? Chests { get; set; }

        /// <summary>The saddles it wears, from a save of either age.</summary>
        public int SaddleCount() => Saddles ?? (Saddled ? 1 : 0);
    }

    /// <summary>One item drop lying (or falling) in the world.</summary>
    public sealed class DropData
    {
        private float? _pickupDelay;

        /// <summary>A <see cref="SaveNames"/> name of the block or item the drop collects as.</summary>
        public string? Item { get; set; }

        public float[]? Position { get; set; }
        public float[]? Velocity { get; set; }

        /// <summary>Seconds since the drop appeared; retained for spin, pulse and age progression.</summary>
        public float? Age { get; set; }

        /// <summary>Seconds this drop waits before nearby collectors may attract it. Missing old-save data uses the default.</summary>
        public float? PickupDelay
        {
            get => _pickupDelay;
            set => _pickupDelay = value is float delay && float.IsFinite(delay) ? delay : null;
        }

        public PlayerSaveData.ToolData? Instance { get; set; }

        /// <summary>A merged stack's size (<c>ItemDrop.Count</c>); omitted for a single drop, and in older saves.</summary>
        public int? Count { get; set; }

        /// <summary>Whether it was left there on purpose, so no pet fetches it (<c>ItemDrop.LaidDown</c>); omitted when not.</summary>
        public bool? LaidDown { get; set; }

        /// <summary>The heading of the tip of a throw stuck in the terrain (a landed javelin); omitted for a loose
        /// drop. One stuck in a mob is saved loose, since it falls out when the mob is gone.</summary>
        public float[]? Stuck { get; set; }
    }
}
