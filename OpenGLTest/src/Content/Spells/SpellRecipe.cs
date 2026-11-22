using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Spells;

/// <summary>
/// One stage of a spell as the builder assembles it: one element, one shape, any distinct modifiers, at most
/// one trigger and distinct reagents up to the staff's sockets. <see cref="Compile"/> turns it into a cost, a validity verdict, a fizzle chance and the effect
/// factors. Everything comes from the parts' data: no rule here ever switches on a part's name, so a new
/// part is a JSON file. The numbers are computed even for an invalid recipe, so the builder can show them
/// while the player is still assembling it.
/// </summary>
public sealed class SpellRecipe
{
    private readonly SpellPart[] _parts;

    /// <summary>A recipe of these parts, in any order.</summary>
    public SpellRecipe(IEnumerable<SpellPart> parts) => _parts = parts.ToArray();

    /// <summary>The recipe's parts.</summary>
    public IReadOnlyList<SpellPart> Parts => _parts;

    /// <summary>The first part of <paramref name="kind"/>, or null when the recipe holds none.</summary>
    public SpellPart? First(SpellPartKind kind)
    {
        foreach (var part in _parts)
        {
            if (part.Kind == kind) return part;
        }
        return null;
    }

    /// <summary>
    /// The fizzle chance of a recipe of this summed complexity: 0 up to
    /// <see cref="SpellConfig.FizzleFreeComplexity"/>, then rising by
    /// <see cref="SpellConfig.FizzleChancePerComplexity"/> per unit, capped at
    /// <see cref="SpellConfig.FizzleMaxChance"/>. Never falls as the complexity grows.
    /// </summary>
    public static float FizzleChanceFor(float complexity) =>
        Math.Clamp((complexity - SpellConfig.FizzleFreeComplexity) * SpellConfig.FizzleChancePerComplexity,
            0f, SpellConfig.FizzleMaxChance);

    /// <summary>
    /// Compiles the recipe. Pure: no roll, no registry read. The verdict checks, in order: exactly one
    /// element, exactly one shape, at most one trigger, no modifier twice, no reagent twice, at most
    /// <paramref name="reagentSockets"/> reagents, and (when <paramref name="allowedTags"/> is given, the
    /// staff's set) every part but a reagent allowed by it. The cost is the summed shares times the parts'
    /// cost factors.
    /// </summary>
    public SpellStats Compile(IReadOnlySet<string>? allowedTags = null, int reagentSockets = int.MaxValue)
    {
        float shareSum = 0f, complexity = 0f, damage = 1f, range = 1f, radius = 1f, speed = 1f, effect = 1f, cost = 1f;
        int elements = 0, shapes = 0, triggers = 0, reagents = 0, extraTargets = 0;
        bool duplicate = false, duplicateReagent = false, disallowed = false, channeled = false;

        for (int i = 0; i < _parts.Length; i++)
        {
            var part = _parts[i];
            shareSum += part.CostShare;
            complexity += part.Complexity;
            damage *= part.DamageFactor;
            range *= part.RangeFactor;
            radius *= part.RadiusFactor;
            speed *= part.SpeedFactor;
            effect *= part.EffectFactor;
            cost *= part.CostFactor;
            extraTargets += part.ExtraTargets;

            switch (part.Kind)
            {
                case SpellPartKind.Element: elements++; break;
                case SpellPartKind.Shape:
                    shapes++;
                    channeled |= part.Channeled;
                    break;
                case SpellPartKind.Trigger: triggers++; break;
                case SpellPartKind.Reagent:
                    reagents++;
                    if (RepeatsEarlier(i)) duplicateReagent = true;
                    continue;
                default:
                    if (RepeatsEarlier(i)) duplicate = true;
                    break;
            }

            if (allowedTags != null && !part.IsAllowedBy(allowedTags)) disallowed = true;
        }

        var verdict = elements == 0 ? SpellVerdict.MissingElement
            : elements > 1 ? SpellVerdict.TooManyElements
            : shapes == 0 ? SpellVerdict.MissingShape
            : shapes > 1 ? SpellVerdict.TooManyShapes
            : triggers > 1 ? SpellVerdict.TooManyTriggers
            : duplicate ? SpellVerdict.DuplicateModifier
            : duplicateReagent ? SpellVerdict.DuplicateReagent
            : reagents > reagentSockets ? SpellVerdict.TooManyReagents
            : disallowed ? SpellVerdict.DisallowedPart
            : SpellVerdict.Valid;

        return new SpellStats(verdict, ManaConfig.StartMax * shareSum * cost, complexity, FizzleChanceFor(complexity),
            damage, range, radius, speed, effect, extraTargets, channeled);
    }

    /// <summary>Whether the part at <paramref name="index"/> has the key (so the kind and name) of a part before it.</summary>
    private bool RepeatsEarlier(int index)
    {
        var key = _parts[index].Key;
        for (int j = 0; j < index; j++)
        {
            if (_parts[j].Key == key) return true;
        }
        return false;
    }
}
