using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.UI.Circle;
using Xunit;

namespace VoxelEngine.Tests.UI.Circle;

/// <summary>
/// The note beside the circle (<see cref="CircleNotes"/>): it names something missing exactly when a bind would be
/// refused, and until a circle was cast once it hints without giving the answer away (no spell name, no fusion's
/// result, no numbers), which the cast then unlocks.
/// </summary>
public sealed class CircleNotesTests
{
    public CircleNotesTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static StaffItem Staff(string name) => (StaffItem)ContentRegistry.RequireItem(name);

    private sealed class CountLedger : IOrbLedger
    {
        public Dictionary<OrbItem, int> Held { get; } = new();

        public int CountOf(OrbItem orb) => Held.GetValueOrDefault(orb);

        public bool Fits(IReadOnlyDictionary<OrbItem, int> delta) => delta.All(p => CountOf(p.Key) + p.Value >= 0);

        public void Apply(IReadOnlyDictionary<OrbItem, int> delta)
        {
            foreach (var (orb, change) in delta) Held[orb] = CountOf(orb) + change;
        }
    }

    private static ArcanaStudy Knowing(IEnumerable<ArcanaAspect> aspects)
    {
        var study = new ArcanaStudy();
        study.Import(new ArcanaSaveData { Learned = aspects.Select(a => a.Id).ToList() });
        return study;
    }

    private static CountLedger Stocked(SpellCircle circle, int perOrb = 1)
    {
        var ledger = new CountLedger();
        foreach (var orb in circle.Orbs) ledger.Held[OrbItem.Filled(orb)] = ledger.CountOf(OrbItem.Filled(orb)) + perOrb;
        return ledger;
    }

    // Circles of every size over a spread of aspects, fused ones included
    private static IEnumerable<SpellCircle> Circles()
    {
        yield return SpellCircle.Empty;
        // Every pair of neighbors under one heart, so the pairs that cancel are among them
        foreach (var first in Catalog.Base)
        foreach (var second in Catalog.Base)
            yield return SpellCircle.Of(Catalog.Base[0]).With(0, new ArcanaOrb(first)).With(1, new ArcanaOrb(second));
        var all = Catalog.All;
        for (var i = 0; i < all.Count; i++)
        {
            var circle = SpellCircle.Of(Catalog.Base[i % Catalog.Base.Count]);
            yield return circle;
            for (var place = 0; place < circle.Ring.Count; place++)
            {
                circle = circle.With(place, new ArcanaOrb(all[(i * 3 + place * 5) % all.Count]));
                yield return circle;
            }
        }
    }

    [Fact]
    public void SomethingIsNamedMissingExactlyWhenTheBindWouldBeRefused()
    {
        var refusals = 0;
        foreach (var staff in new[] { Staff("wooden_staff"), Staff("crystal_staff") })
        foreach (var circle in Circles())
        foreach (var slot in new[] { 0, 1, 7 })
        foreach (var creative in new[] { false, true })
        foreach (var knows in new[] { false, true })
        foreach (var stocked in new[] { false, true })
        {
            var study = knows ? Knowing(Catalog.Base) : new ArcanaStudy();
            var ledger = stocked ? Stocked(circle) : new CountLedger();
            var verdict = CircleBinding.TryBind(staff, default, slot, circle, study, Stocked(circle, stocked ? 1 : 0),
                creative, out _);
            var missing = CircleNotes.Missing(circle, study, staff.Arcana, slot, ledger, creative);
            Assert.True(verdict == CircleVerdict.Ok == (missing.Count == 0),
                $"{staff.Name} slot {slot} '{circle}' creative {creative} knows {knows} stocked {stocked}: {verdict}, missing [{string.Join(" | ", missing)}]");
            Assert.All(missing, line => Assert.False(string.IsNullOrWhiteSpace(line)));
            if (verdict != CircleVerdict.Ok) refusals++;
        }
        Assert.True(refusals > 0);
    }

    [Fact]
    public void AnUntriedCircleHintsWithoutTheAnswerAndTheFirstCastUnlocksIt()
    {
        var crystal = Staff("crystal_staff");
        var fusing = 0;
        foreach (var circle in Circles())
        {
            if (!CircleCompiler.TryCompile(circle, out var reading, out _)) continue;
            var study = Knowing(Catalog.Base);
            var text = string.Join("\n", CircleNotes.Describe(circle, study, crystal.Arcana, 0, Stocked(circle), false)
                .Select(l => l.Text));
            Assert.DoesNotContain(SpellText.Name(reading), text);
            Assert.DoesNotContain(SpellText.Numbers(reading), text);
            foreach (var reaction in reading.Reactions)
            {
                if (reaction.Result is not { } result) continue;
                fusing++;
                Assert.DoesNotContain(result.Name, text, System.StringComparison.OrdinalIgnoreCase);
            }
            // It still says how the spell would travel and what it would cost
            Assert.Contains(reading.Form.Text, text);
            Assert.Contains(CircleNotes.Cost(reading), text);

            Assert.True(study.Discover(reading));
            var known = CircleNotes.Describe(circle, study, crystal.Arcana, 0, Stocked(circle), false);
            Assert.Equal(SpellText.Name(reading), known[0].Text);
            Assert.Contains(known, l => l.Style == CircleNoteStyle.Stat);
        }
        Assert.True(fusing > 0, "no sampled circle fused");
    }

    [Fact]
    public void ANeighborPairThatCancelsIsWarnedAboutInWordsBeforeTheFirstCast()
    {
        var crystal = Staff("crystal_staff");
        var warned = 0;
        foreach (var circle in Circles())
        {
            if (!CircleCompiler.TryCompile(circle, out var reading, out _)) continue;
            var lines = CircleNotes.Describe(circle, Knowing(Catalog.Base), crystal.Arcana, 0, Stocked(circle), false);
            var warnings = lines.Count(l => l.Style == CircleNoteStyle.Warning);
            Assert.True(warnings >= reading.Reactions.Count, $"'{circle}' has {reading.Reactions.Count} reactions, {warnings} warnings");
            warned += reading.Reactions.Count(r => !r.Fuses);
        }
        Assert.True(warned > 0, "no sampled circle canceled");
    }
}
