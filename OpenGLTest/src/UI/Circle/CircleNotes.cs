using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.UI.Circle;

/// <summary>
/// What the circle screen's note says about the circle on the table, GL-free. Until the player has cast that spell
/// once (<see cref="ArcanaStudy.KnowsSpell"/>) it is a hint and never the answer: how the spell would travel, how it
/// feels (the traits' moods), how big its cost is in words, and what the ring does to itself, also in words. Once
/// known it is the name, the full effects and the numbers. Either way <see cref="Missing"/> names plainly everything
/// a bind still lacks: an aspect not learned, an orb not held, a staff too weak.
/// </summary>
public static class CircleNotes
{
    /// <summary>The whole note: what the spell is (or seems), then what is missing.</summary>
    public static List<CircleNoteLine> Describe(SpellCircle circle, ArcanaStudy study, StaffArcanaLimits? limits, int slot,
        IOrbLedger orbs, bool creative, ArcanaCatalog? catalog = null)
    {
        var lines = new List<CircleNoteLine>();
        var untried = false;
        if (!CircleCompiler.TryCompile(circle, out var reading, out _, catalog))
        {
            lines.Add(new CircleNoteLine("An empty circle", CircleNoteStyle.Title));
            lines.Add(new CircleNoteLine(
                "Lay an orb in the heart: it decides what the spell is. The orbs in the ring around it change it.",
                CircleNoteStyle.Body));
            if (circle.RingCount > 0)
                lines.Add(new CircleNoteLine("A ring without a heart does nothing.", CircleNoteStyle.Warning));
        }
        else
        {
            // The numbers and the cost are the ones this staff casts it at
            var favored = limits?.Favors(reading) == true;
            if (favored) reading = limits!.Favor(reading);
            untried = !study.KnowsSpell(reading.Key);
            if (untried) Hint(lines, reading);
            else Known(lines, reading, study);
            if (favored)
                lines.Add(new CircleNoteLine("The staff favors " + SpellText.Favorite(limits!) + ": it costs less and hits harder.",
                    CircleNoteStyle.Body));
        }
        foreach (var missing in Missing(circle, study, limits, slot, orbs, creative))
            lines.Add(new CircleNoteLine(missing, CircleNoteStyle.Missing));
        if (untried)
            lines.Add(new CircleNoteLine("Cast it once and the Codex Arcana writes down what it is.", CircleNoteStyle.Faint));
        return lines;
    }

    /// <summary>
    /// Everything a bind of <paramref name="circle"/> into <paramref name="slot"/> still lacks, each named; empty
    /// exactly when <see cref="CircleBinding.TryBind"/> would accept it.
    /// </summary>
    public static List<string> Missing(SpellCircle circle, ArcanaStudy study, StaffArcanaLimits? limits, int slot,
        IOrbLedger orbs, bool creative)
    {
        var missing = new List<string>();
        if (limits == null)
        {
            missing.Add(SpellText.Verdict(CircleVerdict.NotAnArcanaStaff));
            return missing;
        }
        if (circle.Heart == null) missing.Add("The heart is empty.");
        if (!limits.HasSlot(slot)) missing.Add("This slot of the staff cannot hold a circle.");
        if (circle.RingCount > limits.RingPlaces)
            missing.Add("The staff is too weak: its ring holds only " + limits.RingPlaces + ".");
        var aspects = circle.Orbs.Select(o => o.Aspect).Distinct().ToList();
        foreach (var aspect in aspects.Where(a => !limits.Allows(a)))
            missing.Add("The staff is too weak to channel " + aspect.Name + ".");
        if (circle.Orbs.Any(o => o.Tier > limits.MaxTier)) missing.Add("The staff cannot channel greater aspects.");
        if (creative) return missing;

        foreach (var orb in circle.Orbs.Distinct().Where(o => !study.Knows(o)))
            missing.Add(Named(orb) + " is not learned yet.");
        var delta = CircleBinding.Spend(circle);
        foreach (var (item, change) in delta.OrderBy(p => p.Key.Aspect?.Index ?? -1))
        {
            if (change >= 0 || item.Aspect == null) continue;
            var have = orbs.CountOf(item);
            if (have >= -change) continue;
            var name = Named(new ArcanaOrb(item.Aspect, item.Tier));
            missing.Add(have == 0
                ? "You carry no orb of " + name + "."
                : "You carry " + have + " of the " + -change + " orbs of " + name + ".");
        }
        if (missing.Count == 0 && !orbs.Fits(delta)) missing.Add(SpellText.Verdict(CircleVerdict.NoRoom));
        return missing;
    }

    // The spell as the Codex Arcana has it: its name, what it does, each trait and the numbers
    private static void Known(List<CircleNoteLine> lines, SpellReading reading, ArcanaStudy study)
    {
        lines.Add(new CircleNoteLine(study.NameOf(reading.Key) is { Length: > 0 } own ? own : SpellText.Name(reading),
            CircleNoteStyle.Title));
        lines.Add(new CircleNoteLine(reading.Traits.Count > 0 ? SpellText.Description(reading) : Sentence(reading.Form.Text) + ".",
            CircleNoteStyle.Body));
        lines.Add(new CircleNoteLine(SpellText.SelfDescription(reading), CircleNoteStyle.Body));
        foreach (var reaction in reading.Reactions)
        {
            var (first, second) = Pair(reading, reaction);
            lines.Add(new CircleNoteLine(reaction is { Fuses: true, Result: { } result }
                ? first.Name + " and " + second.Name + " fuse into " + result.Name + "."
                : first.Name + " and " + second.Name + " cancel each other out.", CircleNoteStyle.Warning));
        }
        foreach (var trait in reading.Traits)
            lines.Add(new CircleNoteLine(trait.Trait.Name + " " + trait.Strength + ": " + trait.Trait.Description,
                CircleNoteStyle.Faint));
        lines.Add(new CircleNoteLine(
            "Power " + Number(reading.Power) + (reading.Held ? " a second" : "") + "   Reach " + Number(reading.Reach)
            + "   Size " + Number(reading.Size), CircleNoteStyle.Stat));
        lines.Add(new CircleNoteLine(
            (reading.PaysWithHealth ? "Health " + Number(reading.HealthCost) : "Mana " + Number(reading.ManaCost))
            + (reading.Held ? " a second, held" : " a cast"), CircleNoteStyle.Stat));
    }

    // The spell as it seems before it was ever cast
    private static void Hint(List<CircleNoteLine> lines, SpellReading reading)
    {
        lines.Add(new CircleNoteLine("An untried circle", CircleNoteStyle.Title));
        lines.Add(new CircleNoteLine(
            "It would leave the staff as " + reading.Form.Text
            + (reading.Held ? ", for as long as you hold it." : ", thrown once."), CircleNoteStyle.Body));
        var moods = reading.Traits.Select(t => t.Trait.Mood).Distinct().Take(3).ToList();
        if (moods.Count > 0)
            lines.Add(new CircleNoteLine("It feels " + Join(moods) + ".", CircleNoteStyle.Body));
        lines.Add(new CircleNoteLine(Cost(reading), CircleNoteStyle.Body));
        foreach (var reaction in reading.Reactions)
        {
            var (first, second) = Pair(reading, reaction);
            var pair = "The " + first.Name.ToLowerInvariant() + " and the " + second.Name.ToLowerInvariant() + " beside each other ";
            lines.Add(new CircleNoteLine(pair + (reaction.Fuses ? "run together into something new." : "die."),
                CircleNoteStyle.Warning));
        }
        foreach (var twin in reading.Active.GroupBy(o => o.Aspect).Where(g => g.Count() > 1))
            lines.Add(new CircleNoteLine(
                Count(twin.Count()) + " orbs of " + twin.Key.Name.ToLowerInvariant() + " lean on each other.",
                CircleNoteStyle.Warning));
    }

    /// <summary>A spell's cost as a rough size in words, by its share of a starting mana pool.</summary>
    public static string Cost(SpellReading reading)
    {
        var share = reading.Cost / ManaConfig.StartMax;
        var size = share < CircleCastConfig.HintTrickleShare ? "a trickle"
            : share < CircleCastConfig.HintSmallShare ? "a small draw"
            : share < CircleCastConfig.HintFairShare ? "a fair draw"
            : "a heavy draw";
        var pace = reading.Held ? " every second" : " at a cast";
        return reading.PaysWithHealth
            ? "It is paid in blood: " + size + " on your health" + pace + "."
            : "It would take " + size + " on your mana" + pace + ".";
    }

    private static (ArcanaAspect First, ArcanaAspect Second) Pair(SpellReading reading, RingReaction reaction) =>
        (reading.Circle.Ring[reaction.First]!.Value.Aspect, reading.Circle.Ring[reaction.Second]!.Value.Aspect);

    private static string Named(ArcanaOrb orb) => orb.IsGreater ? "Greater " + orb.Aspect.Name : orb.Aspect.Name;

    private static string Number(float value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Count(int count) => count switch { 2 => "Two", 3 => "Three", 4 => "Four", _ => count.ToString() };

    private static string Join(IReadOnlyList<string> words) => words.Count switch
    {
        1 => words[0],
        2 => words[0] + " and " + words[1],
        _ => string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1],
    };
}
