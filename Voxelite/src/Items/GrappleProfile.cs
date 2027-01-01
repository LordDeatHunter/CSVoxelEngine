namespace VoxelEngine.Items;

/// <summary>
/// What a grappling hook does (an item's <c>equip.grapple</c>, worn in the <see cref="GearSlot.Grapple"/> slot): how far
/// it flies before it comes back (<see cref="Reach"/>, the longest its rope ever lets out) and the top speed holding the
/// key reels its wearer in at (<see cref="ReelSpeed"/>), both in blocks and blocks a second. See
/// <c>Player.Grapple.GrappleHook</c>.
/// </summary>
public sealed record GrappleProfile(float Reach, float ReelSpeed)
{
    /// <summary>The iron hook, thrown by an item that names no model of its own.</summary>
    public const string DefaultHookModel = "assets/models/item/grappling_hook.bbmodel";

    /// <summary>The hemp rope behind it.</summary>
    public const string DefaultRopeModel = "assets/models/item/grapple_rope.bbmodel";

    /// <summary>The Blockbench project of the thrown hook, its rope's end toward +Y.</summary>
    public string HookModel { get; init; } = DefaultHookModel;

    /// <summary>The Blockbench project of one block of its rope, along +Y from its base.</summary>
    public string RopeModel { get; init; } = DefaultRopeModel;

    /// <summary>What the flying hook does to the first mob it meets, or null for one that flies past them.</summary>
    public HookStrike? Strike { get; init; }
}

/// <summary>
/// The blow of a hook that strikes mobs (<c>equip.grapple.strike</c>): its damage, and the status effect it leaves for
/// <see cref="Seconds"/>. The hook comes back from it and never holds on to a mob.
/// </summary>
public sealed record HookStrike(int Damage, string Effect, float Seconds);
