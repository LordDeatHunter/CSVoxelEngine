using System;

namespace VoxelEngine.Simulation;

/// <summary>The weighted roll every spawn rule table shares (<see cref="WildlifeSpawnRules"/>,
/// <see cref="CritterSpawnRules"/>).</summary>
public static class WeightedPick
{
    /// <summary>
    /// The one of <paramref name="rules"/> a <paramref name="roll"/> (uniform in [0, 1)) lands on, each as likely as
    /// its <paramref name="weightOf"/> among them; a rule weighing nothing (one that does not apply) is never
    /// picked. Null when none weighs anything.
    /// </summary>
    public static T? Of<T>(T[] rules, float roll, Func<T, float> weightOf) where T : struct
    {
        var total = 0f;
        foreach (var rule in rules)
            total += MathF.Max(0f, weightOf(rule));
        if (total <= 0f) return null;

        var at = roll * total;
        T? last = null;
        foreach (var rule in rules)
        {
            var weight = weightOf(rule);
            if (weight <= 0f) continue;
            last = rule;
            if (at < weight) return rule;
            at -= weight;
        }
        return last;
    }
}
