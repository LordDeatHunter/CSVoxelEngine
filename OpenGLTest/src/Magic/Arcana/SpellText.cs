using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The words for a spell, generated from data for every possible mix: a name and a one-sentence description for a known
/// spell, a vague hint for one not yet cast, and the line a screen shows for a <see cref="CircleVerdict"/>. A player's
/// own name for a spell (<see cref="ArcanaStudy.NameOf"/>) wins over <see cref="Name"/>.
/// </summary>
public static class SpellText
{
    /// <summary>
    /// The generated name: the form's noun after the strongest ring aspect's adjective (<c>Burning Boulder</c>), or the
    /// fusion's name when that aspect fuses with the heart's (<c>Magma Spray</c>), with a second ring aspect's adjective in
    /// front when there is one; a heart alone is named after its aspect (<c>Fire Spray</c>). A greater heart adds
    /// <c>Greater</c>.
    /// </summary>
    public static string Name(SpellReading reading, ArcanaCatalog? catalog = null)
    {
        catalog ??= ArcanaRegistry.Catalog;
        var heart = reading.Heart.Aspect;
        var lead = reading.Heart.IsGreater ? "Greater " : "";
        var ring = Leading(reading).Where(o => o.Aspect != heart).Select(o => o.Aspect).Distinct().Take(2).ToList();
        if (ring.Count == 0) return $"{lead}{heart.Name} {reading.Form.Noun}";
        var first = !heart.IsFused && !ring[0].IsFused && catalog.FusionOf(heart, ring[0]) is { } fused
            ? fused.Name
            : ring[0].Adjective;
        return ring.Count > 1
            ? $"{lead}{ring[1].Adjective} {first} {reading.Form.Noun}"
            : $"{lead}{first} {reading.Form.Noun}";
    }

    /// <summary>One sentence: the form and what its traits do, strongest first (<c>A thrown boulder that crushes and burns.</c>).</summary>
    public static string Description(SpellReading reading)
    {
        var verbs = reading.Traits.Select(t => t.Trait.Verb).ToList();
        var text = reading.Form.Text;
        return char.ToUpperInvariant(text[0]) + text[1..] + " that " + Join(verbs) + ".";
    }

    /// <summary>
    /// What the spell does cast on yourself: the heart's own self text, then each active ring trait's, strongest first,
    /// from the same data as <see cref="Description"/> (<c>On yourself: your skin turns to stone ... You catch fire
    /// briefly ...</c>). The heart's own traits add nothing here: on yourself its effect is the heart's.
    /// </summary>
    public static string SelfDescription(SpellReading reading)
    {
        var self = Casting.Self.SelfReading.Of(reading);
        var parts = new List<string> { reading.Form.Self };
        foreach (var amount in self.Traits)
            if (!parts.Contains(amount.Trait.Self)) parts.Add(amount.Trait.Self);
        var text = string.Join(" ", parts);
        return "On yourself: " + char.ToLowerInvariant(text[0]) + text[1..];
    }

    /// <summary>The spell's numbers on one line: its power, reach and what a cast costs (<c>Power 2.3  Reach 6  Mana 5.5 a second</c>).</summary>
    public static string Numbers(SpellReading reading) =>
        "Power " + Number(reading.Power) + "  Reach " + Number(reading.Reach) + "  "
        + (reading.PaysWithHealth ? "Health " + Number(reading.HealthCost) : "Mana " + Number(reading.ManaCost))
        + (reading.Held ? " a second" : " a cast");

    private static string Number(float value) => value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The hint the circle shows until the spell is first cast: the form, how many ring orbs, and whether something in
    /// the ring cancels or fuses, without saying what (<c>An untried boulder with two orbs in its ring; something in it fuses.</c>).
    /// </summary>
    public static string Hint(SpellReading reading)
    {
        var count = reading.Circle.RingCount;
        var text = "An untried " + reading.Form.Noun.ToLowerInvariant()
                   + (count == 0 ? " with an empty ring" : $" with {Count(count)} orb{(count == 1 ? "" : "s")} in its ring");
        if (reading.Reactions.Any(r => !r.Fuses)) text += "; something in it cancels out";
        if (reading.Reactions.Any(r => r.Fuses)) text += "; something in it fuses";
        return text + ".";
    }

    /// <summary>The line a screen shows for a refused circle.</summary>
    public static string Verdict(CircleVerdict verdict) => verdict switch
    {
        CircleVerdict.Ok => "Ready.",
        CircleVerdict.NoHeart => "The circle needs a heart.",
        CircleVerdict.NoSuchSlot => "The staff has no such slot.",
        CircleVerdict.RingTooLarge => "The staff cannot hold that many ring orbs.",
        CircleVerdict.GroupNotAllowed => "The staff cannot channel that aspect.",
        CircleVerdict.TierNotAllowed => "The staff cannot channel greater aspects.",
        CircleVerdict.NotLearned => "You have not learned every aspect in the circle.",
        CircleVerdict.MissingOrbs => "You lack a filled orb the circle needs.",
        CircleVerdict.NoRoom => "No room for the empty orbs.",
        CircleVerdict.NotAnArcanaStaff => "This staff cannot hold a circle.",
        _ => verdict.ToString(),
    };

    // The ring contributors, strongest first: greater before normal, then the bigger trait sum, then aspect order
    private static IEnumerable<ArcanaOrb> Leading(SpellReading reading) =>
        reading.Active.OrderByDescending(o => o.Tier)
            .ThenByDescending(o => o.Aspect.Ring.Sum(t => t.Strength))
            .ThenBy(o => o.Aspect.Index);

    private static string Join(IReadOnlyList<string> words) => words.Count switch
    {
        0 => "does nothing more",
        1 => words[0],
        _ => string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1],
    };

    private static string Count(int n) => n switch
    {
        1 => "one",
        2 => "two",
        3 => "three",
        4 => "four",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
