using System.Collections.Generic;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// A loaded block family (<see cref="BlockFamilyExpander"/>): for every rock in its list, the id of each part made
/// for it, and the names of the blocks that sit inside a rock and borrow the rock round them.
/// </summary>
public sealed class BlockFamily(
    string name,
    Dictionary<ushort, Dictionary<string, ushort>> byRock,
    IReadOnlyList<string> embeddedTags,
    IReadOnlyList<string> embeddedBlocks)
{
    /// <summary>The family's file name.</summary>
    public string Name { get; } = name;

    /// <summary>Every rock the family is made for.</summary>
    public IEnumerable<ushort> Rocks => byRock.Keys;

    /// <summary>The tags whose members borrow the rock round them.</summary>
    public IReadOnlyList<string> EmbeddedTags { get; } = embeddedTags;

    /// <summary>The blocks, by name, that borrow the rock round them.</summary>
    public IReadOnlyList<string> EmbeddedBlocks { get; } = embeddedBlocks;

    /// <summary>Whether the family has parts for <paramref name="rock"/>.</summary>
    public bool Has(ushort rock) => byRock.ContainsKey(rock);

    /// <summary>The part <paramref name="part"/> made for <paramref name="rock"/>.</summary>
    public bool TryGetPart(ushort rock, string part, out ushort id)
    {
        id = 0;
        return byRock.TryGetValue(rock, out var parts) && parts.TryGetValue(part, out id);
    }
}
