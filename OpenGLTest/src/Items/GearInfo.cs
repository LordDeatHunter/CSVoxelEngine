using System.Collections.Generic;
using VoxelEngine.Player.Climate;

namespace VoxelEngine.Items;

/// <summary>
/// What a piece of gear is, compiled from its item JSON's <c>equip</c> object: the slot it fits, its fixed stat
/// changes, the set it counts toward, whether it is drawn on the body, the effects it makes its wearer immune to
/// and its passive triggers and abilities.
/// </summary>
/// <param name="Slot">The slot kind it fits.</param>
/// <param name="Modifiers">Its fixed stat changes (armor included).</param>
/// <param name="SetName">The set it belongs to, or null.</param>
/// <param name="Visible">Whether it is drawn on the player's body.</param>
/// <param name="Immune">Status effect names it blocks.</param>
/// <param name="Passives">Its passive triggers.</param>
/// <param name="Abilities">The abilities it grants its wearer.</param>
/// <param name="Climate">Its share of protection against the cold, the scorchlands' heat and the deep heat (hell, the
/// volcano), each 0..1; worn pieces sum (<see cref="GearStatsCalculator.Climate"/>).</param>
/// <param name="Grapple">What it does as a grappling hook (a <see cref="GearSlot.Grapple"/> piece), else null.</param>
/// <param name="Fists">What it adds to a bare hand (a <see cref="GearSlot.Gloves"/> piece with <c>equip.fists</c>), else
/// null.</param>
/// <param name="Glide">How it carries its wearer through the air (a <see cref="GearSlot.Glider"/> piece), else
/// null.</param>
/// <param name="HidesHair">Whether it wraps the head so far that no hair shows (a <see cref="GearSlot.Head"/> piece).</param>
/// <param name="HidesFace">Whether it closes over the face, eyewear included (a <see cref="GearSlot.Head"/> piece).</param>
/// <param name="Heatproof">The share (0..1) of a burn it holds off: that of hot things in the hotbar for a
/// <see cref="GearSlot.Gloves"/> piece (<see cref="Player.HotCarry"/>), that of hot ground for a <see cref="GearSlot.Feet"/>
/// piece (<see cref="Player.HotGround"/>).</param>
/// <param name="Eyewear">The eyewear style its wearer's character shows in place of its own (a
/// <see cref="GearSlot.Accessory"/> piece worn on the eyes), else null.</param>
public sealed record GearInfo(
    GearSlot Slot,
    IReadOnlyList<GearModifier> Modifiers,
    string? SetName,
    bool Visible,
    IReadOnlySet<string> Immune,
    IReadOnlyList<GearPassive> Passives,
    GearAbility Abilities = GearAbility.None,
    ClimateProtection Climate = default,
    GrappleProfile? Grapple = null,
    FistProfile? Fists = null,
    GlideProfile? Glide = null,
    bool HidesHair = false,
    bool HidesFace = false,
    float Heatproof = 0f,
    string? Eyewear = null)
{
    /// <summary>Whether its fixed bonuses do not stack with another unique piece's: of each stat and climate share the
    /// unique pieces worn give, only the strongest counts (<see cref="GearStatsCalculator"/>), so a second copy of a
    /// ring adds nothing. Every accessory is unique; armor adds up as a set.</summary>
    public bool Unique => Slot == GearSlot.Accessory;

    /// <summary>Whether it has a fixed bonus at all (a stat or a climate share), which is what being unique limits.</summary>
    public bool HasBonus => Modifiers.Count > 0 || Climate.Warmth > 0f || Climate.Cooling > 0f || Climate.DeepCooling > 0f;
}
