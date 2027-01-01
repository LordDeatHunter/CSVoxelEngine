using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Items;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// What tames a kind (the entity file's <c>tame</c>): the foods it takes, as item ids and an optional item tag (a
/// <c>"#raw_meat"</c> entry), and the <see cref="Chance"/> that one feeding wins it over. A kind without one is never
/// tamed. GL-free; content is read only through <see cref="ContentRegistry.IsInTag"/>.
/// </summary>
public sealed class TameSpec(IReadOnlySet<ushort> items, IReadOnlyList<string> tags, float chance,
    bool companion = false, bool eatsOffGround = false, bool onlyWornOut = false)
{
    private IReadOnlyList<ushort>? _foods;

    /// <summary>The foods named one by one.</summary>
    public IReadOnlySet<ushort> Items { get; } = items;

    /// <summary>The item tags whose every member is a food too.</summary>
    public IReadOnlyList<string> Tags { get; } = tags;

    /// <summary>The chance, 0..1, that one feeding tames the animal.</summary>
    public float Chance { get; } = chance;

    /// <summary>Whether a tamed one is a companion rather than livestock: nothing hurts it (<see cref="Wildlife.Animal.IsUndying"/>),
    /// it roams round its owner instead of walking at heel, brings them the drops lying about (<see cref="PetFetching"/>)
    /// and never stays behind for good (<see cref="CompanionCatchUp"/>).</summary>
    public bool Companion { get; } = companion;

    /// <summary>Whether a wild one comes for its food lying on the ground and eats it there (<see cref="GroundBait"/>).</summary>
    public bool EatsOffGround { get; } = eatsOffGround;

    /// <summary>Whether a wild one takes food only while it lies worn out by its own temper
    /// (<see cref="Wildlife.Animal.IsWornOut"/>): held out before that, its food neither lures nor calms it.</summary>
    public bool OnlyWornOut { get; } = onlyWornOut;

    /// <summary>Every food it takes, named ones and its tags' members, in the item registry's order. Worked out on the
    /// first ask, once the content is loaded, and kept: the look-at label asks every frame. A content reload makes new
    /// specs with the entity types. Main thread only.</summary>
    public IReadOnlyList<ushort> Foods() => _foods ??= ItemRegistry.All.Select(item => item.Id).Where(Accepts).ToList();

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
