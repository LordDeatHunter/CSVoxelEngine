using System;
using System.Collections.Generic;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Content.Arcana;

/// <summary>Compiles a staff's <c>staff.arcana</c> object into <see cref="StaffArcanaLimits"/>, refusing a bad one naming the item file.</summary>
internal static class StaffArcanaParser
{
    /// <summary>The limits, or null when the staff declares none (it holds no spell circle).</summary>
    internal static StaffArcanaLimits? Parse(ItemDefinition.StaffArcanaDefinition? arcana, string path)
    {
        if (arcana == null) return null;
        if (arcana.Spells is not { } spells || spells < 1 || spells > SpellConfig.StaffMaxSlots)
            throw new InvalidOperationException(
                $"Item '{path}' has staff.arcana.spells {arcana.Spells}; expected 1..{SpellConfig.StaffMaxSlots}.");
        if (arcana.Ring is not { } ring || ring < 0 || ring > ArcanaConfig.RingPlaces)
            throw new InvalidOperationException(
                $"Item '{path}' has staff.arcana.ring {arcana.Ring}; expected 0..{ArcanaConfig.RingPlaces}.");
        if (arcana.Tier is not ({ } tier and (1 or 2)))
            throw new InvalidOperationException($"Item '{path}' has staff.arcana.tier {arcana.Tier}; expected 1 or 2.");
        if (arcana.Groups is not { Length: > 0 } names)
            throw new InvalidOperationException($"Item '{path}' has staff.arcana with no groups; it would channel nothing.");
        var groups = new HashSet<AspectGroup>();
        foreach (var name in names)
        {
            if (ArcanaLoader.ParseGroup(name) is not { } group)
                throw new InvalidOperationException(
                    $"Item '{path}' has staff.arcana group '{name}'; expected everyday, force, oddity or worldly.");
            if (!groups.Add(group))
                throw new InvalidOperationException($"Item '{path}' lists staff.arcana group '{name}' twice.");
        }
        return new StaffArcanaLimits(spells, ring, groups, tier);
    }
}
