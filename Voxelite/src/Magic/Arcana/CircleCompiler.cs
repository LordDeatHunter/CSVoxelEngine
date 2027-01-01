using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The pure compile step from a <see cref="SpellCircle"/> to a <see cref="SpellReading"/>. No dice: the same circle always
/// reads the same. The ring resolves by <see cref="RingReactions"/>; then every contributor (the heart, each active ring
/// orb, each fusion's result) adds its ring traits times its tier, plus its greater version's traits when greater. The
/// form's numbers scale by one plus each trait's per-strength share (never below <see cref="ArcanaConfig.MinStatScale"/>);
/// the cost is the form's plus each trait's per-strength cost, so a stronger spell always costs more.
/// <code>
/// if (CircleCompiler.TryCompile(circle, out var reading, out var verdict))
///     Cast(reading.Form.Form, reading.Traits, reading.Power, reading.Reach);
/// </code>
/// </summary>
public static class CircleCompiler
{
    /// <summary>
    /// Compiles <paramref name="circle"/> against <paramref name="catalog"/> (default the loaded one); false, with the
    /// verdict, when it has no heart. Never throws for any circle of loaded aspects.
    /// </summary>
    public static bool TryCompile(SpellCircle circle, out SpellReading reading, out CircleVerdict verdict,
        ArcanaCatalog? catalog = null)
    {
        reading = null!;
        if (circle.Heart is not { } heart)
        {
            verdict = CircleVerdict.NoHeart;
            return false;
        }
        catalog ??= ArcanaRegistry.Catalog;

        var (places, reactions, active) = RingReactions.Resolve(circle, catalog);
        var strengths = new Dictionary<ArcanaTrait, int>();
        var paysWithHealth = false;
        foreach (var orb in active.Prepend(heart))
        {
            foreach (var t in orb.Aspect.Ring) Add(t.Trait, t.Strength * orb.Tier);
            if (orb.IsGreater)
                foreach (var t in orb.Aspect.Greater.Adds) Add(t.Trait, t.Strength);
            paysWithHealth |= orb.Aspect.PaysWithHealth;
        }
        var traits = strengths.Select(p => new TraitAmount(p.Key, p.Value))
            .OrderByDescending(t => t.Strength).ThenBy(t => t.Trait.Id, StringComparer.Ordinal).ToList();

        var form = heart.Aspect.Heart;
        var cost = form.Cost * (heart.IsGreater ? ArcanaConfig.GreaterHeartCostFactor : 1f);
        float power = 1f, reach = 1f, size = 1f, duration = 1f;
        foreach (var (trait, strength) in traits)
        {
            cost += trait.Cost * strength;
            power += trait.Power * strength;
            reach += trait.Reach * strength;
            size += trait.Size * strength;
            duration += trait.Duration * strength;
        }

        reading = new SpellReading(circle, CircleKey.Of(circle), heart, places, reactions, active, traits, cost,
            paysWithHealth,
            form.Power * Scale(power) * (heart.IsGreater ? ArcanaConfig.GreaterHeartPowerFactor : 1f),
            form.Reach * Scale(reach), form.Size * Scale(size), form.Duration * Scale(duration));
        verdict = CircleVerdict.Ok;
        return true;

        void Add(ArcanaTrait trait, int strength) => strengths[trait] = strengths.GetValueOrDefault(trait) + strength;
    }

    private static float Scale(float value) => MathF.Max(ArcanaConfig.MinStatScale, value);
}
