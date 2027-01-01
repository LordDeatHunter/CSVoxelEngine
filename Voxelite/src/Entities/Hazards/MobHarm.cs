using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// What of the world hurts one mob, the one answer (<see cref="Mob.Harm"/>) both the hazards that bill it
/// (<see cref="MobHazards"/>) and the ones it steers clear of (<see cref="HarmProbe"/>) ask, so a mob walks through
/// exactly what does nothing to it. Read off its kind's data and a champion's trait, never by kind.
/// </summary>
/// <param name="Lava">Burning fluids burn it.</param>
/// <param name="Fire">Block fires and lit campfires set it burning.</param>
/// <param name="Water">Water scalds it (its kind is weak to <see cref="MobWater.SoakedEffect"/>).</param>
/// <param name="Thorns">Blocks that prick mobs prick it.</param>
/// <param name="Mire">It sinks into quicksand and deep mud.</param>
public readonly record struct MobHarm(bool Lava, bool Fire, bool Water, bool Thorns, bool Mire)
{
    /// <summary>Whether anything at all hurts it.</summary>
    public bool Any => Lava || Fire || Water || Thorns || Mire;

    /// <summary>What hurts a mob with nothing special about it: the ground no mob is spawned onto.</summary>
    public static MobHarm Ordinary => new(Lava: true, Fire: true, Water: false, Thorns: true, Mire: true);

    /// <summary>Whether standing in a cell of block <paramref name="id"/> hurts it: a fluid it is hurt by, a block that
    /// pricks mobs or a mire that takes it in. A fire is no block of its own (<see cref="HarmProbe"/> asks the fires).</summary>
    public bool InCell(ushort id)
    {
        if (id == 0) return false;
        if (BlockType.IsFluid(id)) return (Lava && BurningFluid.Is(id)) || (Water && MobWater.IsWater(id));
        return (Mire && BlockType.MireOf(id) != null) || (Thorns && BlockType.ContactOf(id) is { HurtsMobs: true }) || (Water && MobWater.IsWater(id));
    }
}
