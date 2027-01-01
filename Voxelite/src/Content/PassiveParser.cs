using System;
using System.Collections.Generic;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns the passive objects of an item (gear's <c>equip.passives</c>, a blade's <c>onHit</c>, gloves'
/// <c>equip.fists.onHit</c>) into <see cref="GearPassive"/>s, refusing the item (naming its file) when a field is out of
/// range. Effect names are matched later, once the effects have loaded (<see cref="ItemLoader.ValidateGear"/>).</summary>
internal static class PassiveParser
{
    /// <summary>A list of on-hit effects (<paramref name="field"/> names it in errors): empty when none, and each entry
    /// must be an <c>on_hit</c> trigger.</summary>
    internal static IReadOnlyList<GearPassive> OnHitList(ItemDefinition.PassiveDefinition[]? onHit, string field,
        string path)
    {
        if (onHit is not { Length: > 0 }) return [];
        var passives = new GearPassive[onHit.Length];
        for (var i = 0; i < onHit.Length; i++)
        {
            passives[i] = Parse(onHit[i], path);
            if (passives[i].Trigger != PassiveTrigger.OnHit)
                throw new InvalidOperationException($"Item '{path}' has an {field} trigger other than on_hit.");
        }
        return passives;
    }

    /// <summary>One passive: a known trigger, an effect name, a chance in (0, 1], a positive scale and a health share
    /// in (0, 1].</summary>
    internal static GearPassive Parse(ItemDefinition.PassiveDefinition? passive, string path)
    {
        if (passive == null)
            throw new InvalidOperationException($"Item '{path}' has an empty equip.passives entry.");
        var trigger = passive.Trigger?.Trim().ToLowerInvariant() switch
        {
            "on_hit" => PassiveTrigger.OnHit,
            "on_damaged" => PassiveTrigger.OnDamaged,
            "low_health" => PassiveTrigger.LowHealth,
            _ => throw new InvalidOperationException(
                $"Item '{path}' has passive trigger '{passive.Trigger}'; expected on_hit, on_damaged or low_health."),
        };
        if (string.IsNullOrWhiteSpace(passive.Effect))
            throw new InvalidOperationException($"Item '{path}' has a passive with no effect.");
        var chance = passive.Chance ?? 1f;
        if (!float.IsFinite(chance) || chance <= 0f || chance > 1f)
            throw new InvalidOperationException(
                $"Item '{path}' has passive chance {passive.Chance}; expected 0..1 exclusive of 0.");
        var scale = passive.Scale ?? 1f;
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new InvalidOperationException($"Item '{path}' has passive scale {passive.Scale}; expected above 0.");
        var below = passive.Below ?? 0.3f;
        if (!float.IsFinite(below) || below <= 0f || below > 1f)
            throw new InvalidOperationException(
                $"Item '{path}' has passive below {passive.Below}; expected 0..1 exclusive of 0.");
        return new GearPassive(trigger, passive.Effect.Trim(), chance, scale, below);
    }
}
