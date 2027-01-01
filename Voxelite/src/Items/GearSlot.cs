using System;
using VoxelEngine.Config;

namespace VoxelEngine.Items;

/// <summary>Which kind of equipment slot a piece of gear fits.</summary>
public enum GearSlot : byte
{
    Head,
    Chest,
    Legs,
    Feet,
    Gloves,
    Accessory,
    /// <summary>The grappling hook's own slot (<see cref="GearInfo.Grapple"/>), after the accessories.</summary>
    Grapple,
    /// <summary>The slot of what carries its wearer through the air (<see cref="GearInfo.Glide"/>), after the hook's.</summary>
    Glider,
}

/// <summary>Maps gear slot kinds to the player's equipment slot indices (armor slots first, then accessories, then the
/// grappling hook's slot, then the glider's, so a save written before either existed lists the same slots in the same
/// order).</summary>
public static class GearSlots
{
    /// <summary>Whether equipment slot <paramref name="index"/> takes a piece of the given kind.</summary>
    public static bool Fits(GearSlot slot, int index) => IsValid(index) && KindOf(index) == slot;

    /// <summary>Whether a piece in this slot counts toward a set's bonuses: head, chest and legs only. Boots and gloves are free-standing armor.</summary>
    public static bool CountsForSets(GearSlot slot) => slot is GearSlot.Head or GearSlot.Chest or GearSlot.Legs;

    /// <summary>The slot kind an equipment index holds.</summary>
    public static GearSlot KindOf(int index) => index < GearConfig.ArmorSlotCount ? (GearSlot)index
        : index < GearConfig.GrappleSlotIndex ? GearSlot.Accessory
        : index < GearConfig.GliderSlotIndex ? GearSlot.Grapple
        : GearSlot.Glider;

    /// <summary>Whether <paramref name="index"/> names an equipment slot.</summary>
    public static bool IsValid(int index) => index >= 0 && index < GearConfig.EquipmentSlotCount;

    /// <summary>Display name of a slot kind.</summary>
    public static string Label(GearSlot slot) => slot switch
    {
        GearSlot.Head => "Head",
        GearSlot.Chest => "Chest",
        GearSlot.Legs => "Legs",
        GearSlot.Feet => "Feet",
        GearSlot.Gloves => "Hands",
        GearSlot.Grapple => "Grapple",
        GearSlot.Glider => "Glider",
        _ => "Trinket",
    };

    /// <summary>Parses a JSON slot name (case-insensitive); false when unknown.</summary>
    public static bool TryParse(string? text, out GearSlot slot) =>
        Enum.TryParse(text?.Trim(), ignoreCase: true, out slot) && Enum.IsDefined(slot);
}
