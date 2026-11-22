namespace VoxelEngine.Content.Spells;

/// <summary>
/// What role a spell part plays in a <see cref="SpellRecipe"/>. A part's kind is the folder it lies in under
/// <c>assets/data/spell</c>, the lowercase kind name (<see cref="SpellPart.FolderOf"/>).
/// </summary>
public enum SpellPartKind
{
    /// <summary>What the spell is made of (fire, frost, nature); a recipe needs exactly one.</summary>
    Element,

    /// <summary>The spell's form, how it is delivered (bolt, beam, aura, self); a recipe needs exactly one.</summary>
    Shape,

    /// <summary>What changes the spell's numbers (power, range); any number of distinct ones.</summary>
    Modifier,

    /// <summary>What happens where the spell lands (<see cref="SpellOnHit"/>: a burst, a chain, a payload stage); at most one per recipe.</summary>
    Trigger,

    /// <summary>
    /// An item fed into the spell at the table and spent when the spell is bound (<see cref="SpellPart.ItemId"/>):
    /// it changes the stage's numbers. Never learned; any number of distinct ones, up to the staff's sockets.
    /// </summary>
    Reagent
}
