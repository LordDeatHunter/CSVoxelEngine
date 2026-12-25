using System;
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

    /// <summary>The aspect a staff favors as a sentence says it (<c>growth</c>); "" for a staff that favors none.</summary>
    public static string Favorite(StaffArcanaLimits limits) => limits.Favorite is { } id
        ? (ArcanaRegistry.TryGet(id)?.Name ?? id).ToLowerInvariant()
        : "";

    /// <summary>
    /// One sentence: the form and what its traits do, strongest first (<c>A thrown boulder that crushes and burns.</c>).
    /// A trait the heart's text already says (<see cref="HeartForm.Says"/>) is not said again; after a text that has a
    /// clause of its own the traits follow as <c>; it also ...</c> (<c>A maw that seeks food; it also burns.</c>). Each
    /// trait in the ring that adds nothing to the form gets a sentence of its own (<c>Phase adds nothing to a pulse.</c>).
    /// </summary>
    public static string Description(SpellReading reading)
    {
        var form = reading.Form;
        var cast = Casting.SpellForms.Of(form.Form);
        var verbs = reading.Traits.Where(t => !form.Says.Contains(t.Trait.Id))
            .Select(t => cast.Verbs.GetValueOrDefault(t.Trait.Id) ?? t.Trait.Verb).Distinct().ToList();
        var text = char.ToUpperInvariant(form.Text[0]) + form.Text[1..];
        var sentence = verbs.Count == 0 ? text + "." : text + (HasClause(form.Text) ? "; it also " : " that ") + Join(verbs) + ".";
        foreach (var amount in reading.Traits)
            if (cast.AddsNothing.Contains(amount.Trait.Id) && RingAdds(reading, amount.Trait.Id))
                sentence += $" {amount.Trait.Name} adds nothing to {Article(form.Noun.ToLowerInvariant())}.";
        return sentence;
    }

    // Whether a heart's text already has a clause of its own, so the traits cannot follow it as another "that"
    private static bool HasClause(string text) =>
        text.Contains(" that ", StringComparison.Ordinal) || text.Contains(" where ", StringComparison.Ordinal)
                                                          || text.Contains(" which ", StringComparison.Ordinal);

    // Whether an orb in the ring brings the trait, on top of what the heart has of it
    private static bool RingAdds(SpellReading reading, string traitId) => reading.Active.Any(orb =>
        orb.Aspect.Ring.Any(t => t.Trait.Id == traitId) || (orb.IsGreater && orb.Aspect.Greater.Adds.Any(t => t.Trait.Id == traitId)));

    private static string Article(string noun) => ("aeiou".Contains(noun[0]) ? "an " : "a ") + noun;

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
