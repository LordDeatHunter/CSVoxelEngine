using System;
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
        return new GrappleProfile(reach, reel);
    }
}
