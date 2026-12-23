namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>The <see cref="Pharaoh"/>'s clips that a client's mirror replays from the attack count
/// (<see cref="RealmMob.AttackCount"/>, one variant each): its three attacks, its stagger, the rage of its cracking mask
/// and the first one, rising from the throne.</summary>
public enum PharaohMove
{
    /// <summary>Three cuts of the khopesh (<c>combo</c>, an <c>impact</c> at each).</summary>
    Combo,
    /// <summary>The crook raised (<c>summon</c>): the chamber's mummies rise, or a sandstorm with none left.</summary>
    Summon,
    /// <summary>The cursed bolt thrown from the crook (<c>curse</c>, released at <c>release</c>).</summary>
    Curse,
    /// <summary>Reeling from a heavy blow (<c>stagger</c>).</summary>
    Stagger,
    /// <summary>At half health the mask cracks (<c>phase</c>).</summary>
    Phase,
    /// <summary>Rising from the throne (<c>stand</c>).</summary>
    Stand,
}
