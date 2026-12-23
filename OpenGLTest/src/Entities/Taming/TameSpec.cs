using System.Collections.Generic;
using VoxelEngine.Content;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// What tames a kind (the entity file's <c>tame</c>): the foods it takes, as item ids and an optional item tag (a
/// <c>"#raw_meat"</c> entry), and the <see cref="Chance"/> that one feeding wins it over. A kind without one is never
/// tamed. GL-free; content is read only through <see cref="ContentRegistry.IsInTag"/>.
/// </summary>
public sealed class TameSpec(IReadOnlySet<ushort> items, IReadOnlyList<string> tags, float chance)
{
    /// <summary>The foods named one by one.</summary>
    public IReadOnlySet<ushort> Items { get; } = items;

    /// <summary>The item tags whose every member is a food too.</summary>
    public IReadOnlyList<string> Tags { get; } = tags;

    /// <summary>The chance, 0..1, that one feeding tames the animal.</summary>
    public float Chance { get; } = chance;

    /// <summary>Whether <paramref name="id"/> is one of its foods.</summary>
    public bool Accepts(ushort id)
    {
        if (id == 0) return false;
        if (Items.Contains(id)) return true;
        foreach (var tag in Tags)
            if (ContentRegistry.IsInTag(tag, id)) return true;
        return false;
    }
}
