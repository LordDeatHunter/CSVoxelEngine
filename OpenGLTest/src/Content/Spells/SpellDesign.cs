using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Spells;

/// <summary>
/// A whole spell as a staff slot holds it: one or more stages, each a <see cref="SpellRecipe"/>. The first
/// stage is what the cast delivers; every later stage is the payload the stage before it casts where it
/// lands, so a stage that another follows must carry a <see cref="SpellOnHit.Payload"/> trigger and the
/// last one must not. A slot stores the design as flat part keys with <see cref="StageSeparator"/> between
/// stages (<see cref="Keys"/>, <see cref="TryParse(IReadOnlyList{string}, out SpellDesign, out string?)"/>),
/// so a single-stage design is exactly a recipe's key list. Immutable, GL-free and pure.
/// </summary>
public sealed class SpellDesign
{
    /// <summary>The key that ends one stage and starts the next in a slot's key list; never a part key (those hold a slash).</summary>
    public const string StageSeparator = ">";

    private readonly SpellRecipe[] _stages;

    /// <summary>A design of these stages, first to last; no stages at all is one empty stage.</summary>
    public SpellDesign(IEnumerable<IEnumerable<SpellPart>> stages)
    {
        _stages = stages.Select(parts => new SpellRecipe(parts)).ToArray();
        if (_stages.Length == 0) _stages = [new SpellRecipe([])];
    }

    /// <summary>A design of one stage holding <paramref name="parts"/>.</summary>
    public static SpellDesign Single(IEnumerable<SpellPart> parts) => new([parts]);

    /// <summary>The stages, first (what the cast delivers) to last; never empty.</summary>
    public IReadOnlyList<SpellRecipe> Stages => _stages;

    /// <summary>Every part of every stage, in stage order.</summary>
    public IEnumerable<SpellPart> AllParts => _stages.SelectMany(stage => stage.Parts);

    /// <summary>
    /// Reads a slot's key list through <paramref name="lookup"/>. False, naming the first key the lookup
    /// does not know, with <paramref name="design"/> an empty design.
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> keys, Func<string, SpellPart?> lookup, out SpellDesign design,
        out string? missingKey)
    {
        missingKey = null;
        var stages = new List<List<SpellPart>> { new() };
        foreach (var key in keys)
        {
            if (string.Equals(key, StageSeparator, StringComparison.Ordinal))
            {
                stages.Add([]);
                continue;
            }
            if (lookup(key) is not { } part)
            {
                missingKey = key;
                design = new SpellDesign([]);
                return false;
            }
            stages[^1].Add(part);
        }
        design = new SpellDesign(stages);
        return true;
    }

    /// <summary><see cref="TryParse(IReadOnlyList{string}, Func{string, SpellPart?}, out SpellDesign, out string?)"/> against <see cref="SpellPartRegistry"/>.</summary>
    public static bool TryParse(IReadOnlyList<string> keys, out SpellDesign design, out string? missingKey) =>
        TryParse(keys, SpellPartRegistry.TryGetByKey, out design, out missingKey);

    /// <summary>The design as a slot stores it: every stage's part keys, <see cref="StageSeparator"/> between stages.</summary>
    public string[] Keys()
    {
        var keys = new List<string>();
        for (var i = 0; i < _stages.Length; i++)
        {
            if (i > 0) keys.Add(StageSeparator);
            foreach (var part in _stages[i].Parts) keys.Add(part.Key);
        }
        return keys.ToArray();
    }

    /// <summary>
    /// Compiles the whole design. The verdict is the first stage verdict that is not valid, else the first
    /// broken stage link (<see cref="SpellVerdict.StageWithoutPayload"/>,
    /// <see cref="SpellVerdict.MissingPayloadStage"/>), else <see cref="SpellVerdict.TooManyStages"/> past
    /// <paramref name="maxStages"/>. The cost sums the stages, each deeper one multiplied once more by
    /// <see cref="SpellConfig.StageCostFactor"/>; the complexity sums them plus
    /// <see cref="SpellConfig.StageComplexity"/> per payload stage, so a deeper design never costs or
    /// fizzles less. Each stage may hold up to <paramref name="reagentSockets"/> reagents. The factors are
    /// the first stage's (each stage's own come from <see cref="SpellRecipe.Compile"/>).
    /// </summary>
    public SpellStats Compile(IReadOnlySet<string>? allowedTags = null, int maxStages = SpellConfig.MaxStages,
        int reagentSockets = int.MaxValue)
    {
        var verdict = SpellVerdict.Valid;
        float cost = 0f, complexity = 0f, depthFactor = 1f;
        SpellStats first = default;

        for (var i = 0; i < _stages.Length; i++)
        {
            var stats = _stages[i].Compile(allowedTags, reagentSockets);
            if (i == 0) first = stats;
            cost += stats.Cost * depthFactor;
            complexity += stats.Complexity + (i > 0 ? SpellConfig.StageComplexity : 0f);
            depthFactor *= SpellConfig.StageCostFactor;

            if (verdict != SpellVerdict.Valid) continue;
            var casts = _stages[i].First(SpellPartKind.Trigger)?.OnHit == SpellOnHit.Payload;
            var last = i == _stages.Length - 1;
            verdict = !stats.IsValid ? stats.Verdict
                : !last && !casts ? SpellVerdict.StageWithoutPayload
                : last && casts ? SpellVerdict.MissingPayloadStage
                : SpellVerdict.Valid;
        }

        if (verdict == SpellVerdict.Valid && _stages.Length > Math.Min(maxStages, SpellConfig.MaxStages))
            verdict = SpellVerdict.TooManyStages;

        return first with
        {
            Verdict = verdict, Cost = cost, Complexity = complexity, FizzleChance = SpellRecipe.FizzleChanceFor(complexity),
        };
    }
}
