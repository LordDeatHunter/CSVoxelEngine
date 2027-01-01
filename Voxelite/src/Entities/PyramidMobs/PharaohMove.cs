namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>The moves of a <see cref="Pharaoh"/>, each its attack variant: the attack count a server broadcasts names it, so a
/// client's mirror plays the same clip.</summary>
public enum PharaohMove
{
    /// <summary>Three cuts of the khopesh, the last straight down, each a hit at its impact.</summary>
    Combo,

    /// <summary>The crook raised: the sarcophagi of the chamber open.</summary>
    Summon,

    /// <summary>The crook thrust out: a fan of cursed orbs, or one that hunts.</summary>
    Curse,

    /// <summary>Staggered by a heavy blow.</summary>
    Stagger,

    /// <summary>The mask cracks: his rage begins.</summary>
    Phase,

    /// <summary>Rising from the throne.</summary>
    Stand,

    /// <summary>Two cuts, then one all round him.</summary>
    ComboSpin,

    /// <summary>He falls apart into sand, runs over the floor and forms beside a fighter with a cut.</summary>
    SandStep,

    /// <summary>The spectral crook thrown along a line, dragging whom it catches to his feet.</summary>
    Pull,

    /// <summary>The khopesh thrown across the hall; it comes back another way.</summary>
    Throw,

    /// <summary>The crook driven down: obelisks break out of the floor and burn the hall with sunbeams.</summary>
    Obelisks,

    /// <summary>A sweep of the crook that calls scarabs out of the walls.</summary>
    Scarabs,

    /// <summary>Both arms raised: the hall fills with driving sand but for one calm eye.</summary>
    Storm,

    /// <summary>His rage's great work: the sun disc under the ceiling, and only the shadows of the obelisks are safe.</summary>
    Judgment,

    /// <summary>Sand raised about him that swallows shots from afar.</summary>
    Ward,
}
