namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of one requirement in a <see cref="QuestDefinition"/>'s <c>requirements</c>.</summary>
public sealed class QuestRequirementDefinition
{
    /// <summary><c>obtain</c>, <c>craft</c> (an item), <c>break</c>, <c>place</c> (a block), <c>kill</c> (an entity),
    /// <c>study</c> or <c>unlock</c> (an aspect), <c>learn</c>, <c>bind</c> or <c>discover</c> (the spell circles:
    /// nothing named, only a count). Required.</summary>
    public string? Type { get; set; }

    /// <summary>The item (or block item) an <c>obtain</c> or <c>craft</c> requirement names.</summary>
    public string? Item { get; set; }

    /// <summary>A tag (<c>assets/data/tags/&lt;name&gt;.json</c>) an <c>obtain</c> or <c>craft</c> requirement names
    /// instead of one item: any member counts, and an obtain sums what is held across them. Exclusive with <see cref="Item"/>.</summary>
    public string? Tag { get; set; }

    /// <summary>The display name of a <see cref="Tag"/> requirement ("Any Copper or Tin Cast"); default the tag name.</summary>
    public string? Label { get; set; }

    /// <summary>The block a <c>break</c> or <c>place</c> requirement names.</summary>
    public string? Block { get; set; }

    /// <summary>The entity file name a <c>kill</c> requirement names.</summary>
    public string? Entity { get; set; }

    /// <summary>The aspect file name a <c>study</c> or <c>unlock</c> requirement names. A study's count is how many
    /// different items of it to study; an unlock takes no count and is met once the aspect is mastered (its last
    /// stage reached, every rune it teaches learned), so the quest never says which items carry it.</summary>
    public string? Aspect { get; set; }

    /// <summary>How many, at least 1; default 1. For <c>obtain</c>, the stack the inventory must hold at once; for
    /// <c>study</c>, how many different items of the aspect, no more than it has.</summary>
    public int? Count { get; set; }
}
