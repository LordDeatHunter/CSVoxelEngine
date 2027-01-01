using System;
using System.IO;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns a piece of gear's <c>equip.grapple</c> object into a <see cref="GrappleProfile"/>, refusing the item
/// (naming its file) when the object and the slot disagree or a field is out of range. Called by
/// <see cref="ItemLoader.ParseEquip"/>.</summary>
internal static class GrappleParser
{
    /// <summary>The profile of a piece worn in <paramref name="slot"/>: required in the grapple slot, refused elsewhere.</summary>
    internal static GrappleProfile? Parse(ItemDefinition.GrappleDefinition? grapple, GearSlot slot, string path)
    {
        if (slot != GearSlot.Grapple)
        {
            if (grapple != null)
                throw new InvalidOperationException($"Item '{path}' has equip.grapple but its slot is not grapple.");
            return null;
        }
        if (grapple == null)
            throw new InvalidOperationException($"Item '{path}' is worn in the grapple slot but has no equip.grapple.");
        if (grapple.Reach is not { } reach || !(reach >= 4f && reach <= 64f))
            throw new InvalidOperationException($"Item '{path}' has equip.grapple.reach {grapple.Reach}; expected 4..64.");
        if (grapple.ReelSpeed is not { } reel || !(reel >= 2f && reel <= 40f))
            throw new InvalidOperationException(
                $"Item '{path}' has equip.grapple.reelSpeed {grapple.ReelSpeed}; expected 2..40.");
        return new GrappleProfile(reach, reel)
        {
            HookModel = Model(grapple.HookModel, "hookModel", GrappleProfile.DefaultHookModel, path),
            RopeModel = Model(grapple.RopeModel, "ropeModel", GrappleProfile.DefaultRopeModel, path),
            Strike = ParseStrike(grapple.Strike, path),
        };
    }

    private static string Model(string? named, string field, string fallback, string path)
    {
        if (named == null) return fallback;
        if (!File.Exists(named))
            throw new InvalidOperationException($"Item '{path}' has equip.grapple.{field} '{named}', which is no file.");
        return named;
    }

    // The effect's name is checked with the other gear effects, once the effects are loaded (ItemLoader.ValidateGear)
    private static HookStrike? ParseStrike(ItemDefinition.HookStrikeDefinition? strike, string path)
    {
        if (strike == null) return null;
        if (strike.Damage is not { } damage || damage is < 1 or > 20)
            throw new InvalidOperationException(
                $"Item '{path}' has equip.grapple.strike.damage {strike.Damage}; expected 1..20.");
        if (string.IsNullOrWhiteSpace(strike.Effect))
            throw new InvalidOperationException($"Item '{path}' has an equip.grapple.strike without an effect.");
        if (strike.Seconds is not { } seconds || !(seconds >= 0.5f && seconds <= 20f))
            throw new InvalidOperationException(
                $"Item '{path}' has equip.grapple.strike.seconds {strike.Seconds}; expected 0.5..20.");
        return new HookStrike(damage, strike.Effect, seconds);
    }
}
