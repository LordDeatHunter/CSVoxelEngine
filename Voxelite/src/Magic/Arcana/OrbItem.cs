using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// One kind of orb item: an empty orb of a tier, or a filled orb of an aspect at a tier. Each kind is its own stackable
/// item id (<see cref="ItemName"/>), so orbs stack by plain counts in the misc pool like any material; only a partly
/// filled orb is an instance (<see cref="PartialItemName"/> with an <see cref="OrbFillComponent"/>).
/// </summary>
/// <param name="Aspect">The aspect it holds, or null for an empty orb.</param>
/// <param name="Tier">1 for a normal orb, 2 for a greater one.</param>
public readonly record struct OrbItem(ArcanaAspect? Aspect, int Tier)
{
    /// <summary>The empty orb of <paramref name="tier"/>.</summary>
    public static OrbItem Empty(int tier) => new(null, tier);

    /// <summary>The filled orb that holds <paramref name="orb"/>.</summary>
    public static OrbItem Filled(ArcanaOrb orb) => new(orb.Aspect, orb.Tier);

    /// <summary>Whether it holds nothing.</summary>
    public bool IsEmpty => Aspect == null;

    /// <summary>
    /// The item file name: <c>orb_empty</c>, <c>orb_&lt;aspect&gt;</c>, <c>greater_orb_empty</c>,
    /// <c>greater_orb_&lt;aspect&gt;</c> (fused aspects included: <c>orb_steam</c>).
    /// </summary>
    public string ItemName => Prefix(Tier) + (Aspect?.Id ?? "empty");

    /// <summary>The item file name of a partly filled orb of <paramref name="tier"/>: <c>orb_partial</c> or <c>greater_orb_partial</c>.</summary>
    public static string PartialItemName(int tier) => Prefix(tier) + "partial";

    /// <summary>How many gas units fill an orb of <paramref name="tier"/>.</summary>
    public static int Capacity(int tier) => tier >= 2 ? ArcanaConfig.GreaterOrbCapacity : ArcanaConfig.OrbCapacity;

    private static string Prefix(int tier) => tier >= 2 ? "greater_orb_" : "orb_";

    /// <inheritdoc/>
    public override string ToString() => ItemName;
}
