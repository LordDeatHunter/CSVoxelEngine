namespace VoxelEngine.Items;

/// <summary>Outcome of <see cref="Item.OnUse"/>: did the use take effect, what the tool morphs
/// into, and whether the player punches. The caller applies the morph; durability, cooldown
/// and stack spending already happened inside the override through <see cref="ItemUseContext"/>.
/// <paramref name="Attempted"/> marks a use that was made and failed (a spark that did not catch): it swings and
/// sounds like the use, and changes nothing.
/// </summary>
public readonly record struct ItemUseResult(bool Applied, ushort? MorphToId, bool Punch, bool Attempted = false)
{
    /// <summary>The sound group of this very use (the fluid a bucket scooped has its own), or null for the item's.</summary>
    public string? Sfx { get; init; }

    /// <summary>Whether the use is heard (the item's use sound): it took effect, or it was tried and failed.</summary>
    public bool Sounds => Applied || Attempted;

    /// <summary>The use was made and failed: the swing and the sound of it, no effect and no morph.</summary>
    public static ItemUseResult Failed => new(false, null, true, Attempted: true);

    /// <summary>The aim missed or refused: no morph, no punch.</summary>
    public static ItemUseResult Ignored => new(false, null, false);

    /// <summary>The use took effect; <paramref name="morphToId"/> swaps the tool instance, or
    /// null to keep it (durability/stack paths).</summary>
    public static ItemUseResult Succeed(ushort? morphToId, bool punch = true) =>
        new(true, morphToId, punch);
}
