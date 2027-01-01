using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns a pair of gloves' <c>equip.fists</c> object into a <see cref="FistProfile"/>, refusing the item (naming
/// its file) when the piece is not worn in the gloves slot, a field is out of range or the object adds nothing. Called by
/// <see cref="ItemLoader.ParseEquip"/>.</summary>
internal static class FistsParser
{
    // Bounds that keep a fist a fist: a few points at most, and a hand's block share well under any tool's
    private const int MaxDamage = 5;
    private const float MaxBlockDamage = 0.25f;

    /// <summary>The profile of a piece worn in <paramref name="slot"/>: optional on gloves, refused on any other slot.</summary>
    internal static FistProfile? Parse(ItemDefinition.FistsDefinition? fists, GearSlot slot, string path)
    {
        if (fists == null) return null;
        if (slot != GearSlot.Gloves)
            throw new InvalidOperationException($"Item '{path}' has equip.fists but its slot is not gloves.");
        var damage = Whole(fists.Damage, "damage", path);
        var undead = Whole(fists.UndeadDamage, "undeadDamage", path);
        var block = fists.BlockDamage ?? 0f;
        if (!float.IsFinite(block) || block < 0f || block > MaxBlockDamage)
            throw new InvalidOperationException(
                $"Item '{path}' has equip.fists.blockDamage {fists.BlockDamage}; expected 0..{MaxBlockDamage}.");
        var onHit = PassiveParser.OnHitList(fists.OnHit, "equip.fists.onHit", path);
        if (damage == 0 && undead == 0 && block == 0f && onHit.Count == 0)
            throw new InvalidOperationException($"Item '{path}' has an equip.fists object that adds nothing.");
        return new FistProfile(damage, block, undead, onHit);
    }

    private static int Whole(int? value, string field, string path)
    {
        var points = value ?? 0;
        if (points < 0 || points > MaxDamage)
            throw new InvalidOperationException($"Item '{path}' has equip.fists.{field} {points}; expected 0..{MaxDamage}.");
        return points;
    }
}
