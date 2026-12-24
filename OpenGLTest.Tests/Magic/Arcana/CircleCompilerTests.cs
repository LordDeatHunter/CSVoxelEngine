using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>
/// The spell circle's rules over the shipped aspects (<see cref="CircleCompiler"/>, <see cref="RingReactions"/>,
/// <see cref="CircleKey"/>, <see cref="SpellText"/>): turning or mirroring a circle never changes the spell, opposites
/// cancel only as neighbors, a torn orb stays itself, every mix compiles or gives a verdict and a stronger one costs more.
/// </summary>
public sealed class CircleCompilerTests
{
    public CircleCompilerTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static ArcanaOrb Orb(string id, int tier = 1) => new(ArcanaRegistry.Require(id), tier);

    private static SpellReading Read(SpellCircle circle)
    {
        Assert.True(CircleCompiler.TryCompile(circle, out var reading, out var verdict), verdict.ToString());
        return reading;
    }

    // Every orb a ring place can hold, both tiers, and an empty place
    private static List<ArcanaOrb?> Places() =>
        Catalog.All.SelectMany(a => new ArcanaOrb?[] { new ArcanaOrb(a), new ArcanaOrb(a, 2) }).Append(null).ToList();

    // A deterministic sample of full circles: every heart with seeded random rings of every size
    private static IEnumerable<SpellCircle> Sample(int perHeart)
    {
        var random = new Random(1234);
        var places = Places();
        foreach (var heart in places.OfType<ArcanaOrb>())
            for (var i = 0; i < perHeart; i++)
            {
                var circle = SpellCircle.Empty.WithHeart(heart);
                var size = i % (ArcanaConfig.RingPlaces + 1);
                foreach (var place in Enumerable.Range(0, ArcanaConfig.RingPlaces).OrderBy(_ => random.Next()).Take(size))
                    circle = circle.With(place, places[random.Next(places.Count - 1)]);
                yield return circle;
            }
    }

    private static string Traits(SpellReading r) => string.Join(",", r.Traits.Select(t => $"{t.Trait.Id}{t.Strength}"));

    [Fact]
    public void TurningOrMirroringACircleNeverChangesTheSpell()
    {
        foreach (var circle in Sample(60))
        {
            var reading = Read(circle);
            foreach (var turned in Enumerable.Range(0, 4).SelectMany(s => new[] { circle.Rotated(s), circle.Mirrored().Rotated(s) }))
            {
                var other = Read(turned);
                Assert.Equal(reading.Key, other.Key);
                Assert.Equal(Traits(reading), Traits(other));
                Assert.Equal(reading.Cost, other.Cost, 4);
                Assert.Equal(reading.Power, other.Power, 4);
                Assert.Equal(SpellText.Name(reading), SpellText.Name(other));
                Assert.Equal(reading.Reactions.Count(r => r.Fuses), other.Reactions.Count(r => r.Fuses));
                Assert.Equal(reading.Reactions.Count(r => !r.Fuses), other.Reactions.Count(r => !r.Fuses));
            }
        }
    }

    [Fact]
    public void TheReactionsTurnWithTheCircle()
    {
        foreach (var circle in Sample(20))
        {
            var places = Read(circle).Places;
            for (var steps = 0; steps < 4; steps++)
            {
                var turned = Read(circle.Rotated(steps)).Places;
                for (var i = 0; i < 4; i++) Assert.Equal(places[i], turned[(i + steps) % 4]);
            }
            var mirrored = Read(circle.Mirrored()).Places;
            for (var i = 0; i < 4; i++) Assert.Equal(places[i], mirrored[(4 - i) % 4]);
        }
    }

    [Fact]
    public void OppositeNeighborsCancelButOppositesKeptApartDoNot()
    {
        var pair = Catalog.Base.First(a => a.Opposite != null);
        var opposite = pair.Opposite!;
        var heart = Orb("earth");
        var neighbors = Read(SpellCircle.Empty.WithHeart(heart).With(0, new ArcanaOrb(pair)).With(1, new ArcanaOrb(opposite)));
        Assert.Equal(PlaceState.Cancelled, neighbors.Places[0]);
        Assert.Equal(PlaceState.Cancelled, neighbors.Places[1]);
        Assert.Empty(neighbors.Active);

        var apart = Read(SpellCircle.Empty.WithHeart(heart).With(0, new ArcanaOrb(pair)).With(2, new ArcanaOrb(opposite)));
        Assert.All(new[] { apart.Places[0], apart.Places[2] }, p => Assert.Equal(PlaceState.Active, p));
        Assert.Equal(2, apart.Active.Count);
    }

    [Fact]
    public void TheHeartNeverCancelsOrFuses()
    {
        foreach (var aspect in Catalog.Base)
        {
            var partners = Catalog.Base.Where(o => o == aspect.Opposite || Catalog.FusionOf(aspect, o) != null);
            foreach (var partner in partners)
            {
                var reading = Read(SpellCircle.Of(aspect).With(0, new ArcanaOrb(partner)));
                Assert.Empty(reading.Reactions);
                Assert.Equal(PlaceState.Active, reading.Places[0]);
            }
        }
    }

    [Fact]
    public void NeighborsThatFuseBecomeOneFusedOrbAtTheWeakerTier()
    {
        foreach (var fused in Catalog.Fused)
        {
            var (first, second) = fused.Parents!.Value;
            var reading = Read(SpellCircle.Of(ArcanaRegistry.Require("earth"))
                .With(1, new ArcanaOrb(first, 2)).With(2, new ArcanaOrb(second)));
            var fusion = Assert.Single(reading.Reactions);
            Assert.True(fusion.Fuses);
            Assert.Same(fused, fusion.Result);
            Assert.Equal(1, fusion.Tier);
            Assert.Equal(new ArcanaOrb(fused), Assert.Single(reading.Active));
        }
    }

    [Fact]
    public void AnOrbTornBetweenTwoFusionsStaysItself()
    {
        // An aspect that fuses with two different partners, set between them
        var (middle, left, right) = Catalog.Base.SelectMany(m => Catalog.Base.SelectMany(a => Catalog.Base
                .Where(b => b != a && Catalog.FusionOf(m, a) != null && Catalog.FusionOf(m, b) != null
                            && Catalog.FusionOf(a, b) == null && a.Opposite != b)
                .Select(b => (m, a, b))))
            .First();
        var reading = Read(SpellCircle.Of(ArcanaRegistry.Require("soul"))
            .With(0, new ArcanaOrb(left)).With(1, new ArcanaOrb(middle)).With(2, new ArcanaOrb(right)));
        Assert.DoesNotContain(reading.Reactions, r => r.Fuses);
        Assert.Equal(3, reading.Active.Count);
    }

    [Fact]
    public void EveryHeartWithEveryRingOfEverySizeCompilesOrGivesAVerdict()
    {
        var places = Places();
        // Exhaustive for one and two ring orbs in neighboring places, sampled for fuller rings
        foreach (var heart in places.OfType<ArcanaOrb>())
            foreach (var a in places)
                foreach (var b in places)
                {
                    var circle = SpellCircle.Empty.WithHeart(heart).With(0, a).With(1, b);
                    var reading = Read(circle);
                    Assert.True(reading.Cost > 0f && float.IsFinite(reading.Cost));
                    Assert.True(reading.Power > 0f && reading.Reach > 0f && reading.Size > 0f && reading.Duration >= 0f);
                    Assert.NotEqual(reading.Held, reading.Chargeable);
                }
        foreach (var circle in Sample(40)) Read(circle);
        Assert.False(CircleCompiler.TryCompile(SpellCircle.Empty.With(0, Orb("fire")), out _, out var verdict));
        Assert.Equal(CircleVerdict.NoHeart, verdict);
    }

    [Fact]
    public void AStrongerCircleNeverCostsLess()
    {
        foreach (var circle in Sample(30))
        {
            var cost = Read(circle).Cost;
            // Raising any orb to greater
            if (circle.Heart is { IsGreater: false } heart)
                Assert.True(Read(circle.WithHeart(new ArcanaOrb(heart.Aspect, 2))).Cost > cost);
            for (var i = 0; i < 4; i++)
                if (circle.Ring[i] is { IsGreater: false } orb)
                    Assert.True(Read(circle.With(i, new ArcanaOrb(orb.Aspect, 2))).Cost >= cost);
        }
        // A ring orb with no neighbor to react with always adds cost
        foreach (var aspect in Catalog.All)
            Assert.True(Read(SpellCircle.Of(ArcanaRegistry.Require("fire")).With(0, new ArcanaOrb(aspect))).Cost
                        > Read(SpellCircle.Of(ArcanaRegistry.Require("fire"))).Cost);
    }

    [Fact]
    public void BloodIsPaidWithHealthWhereverItIsActive()
    {
        var blood = Catalog.Base.First(a => a.PaysWithHealth);
        var other = Catalog.Base.First(a => !a.PaysWithHealth && a.Opposite == null && Catalog.FusionOf(a, blood) == null);
        Assert.True(Read(SpellCircle.Of(blood)).PaysWithHealth);
        var ring = Read(SpellCircle.Of(other).With(0, new ArcanaOrb(blood)));
        Assert.True(ring.PaysWithHealth);
        Assert.Equal(0f, ring.ManaCost);
        Assert.True(ring.HealthCost > 0f);
        Assert.False(Read(SpellCircle.Of(other)).PaysWithHealth);
    }

    [Fact]
    public void AKeyParsesBackToACircleThatReadsTheSame()
    {
        foreach (var circle in Sample(10))
        {
            var reading = Read(circle);
            Assert.True(CircleKey.IsKey(reading.Key));
            Assert.True(SpellCircle.TryParse(reading.Key, out var back));
            Assert.Equal(Traits(reading), Traits(Read(back)));
            Assert.True(SpellCircle.TryParse(circle.ToText(), out var same));
            Assert.Equal(circle, same);
        }
        Assert.False(SpellCircle.TryParse("fire:quartz,_,_,_", out _));
        Assert.False(SpellCircle.TryParse("fire:_,_,_", out _));
    }

    [Fact]
    public void EveryMixHasANameADescriptionAndAHint()
    {
        foreach (var circle in Sample(10))
        {
            var reading = Read(circle);
            foreach (var text in new[] { SpellText.Name(reading), SpellText.Description(reading), SpellText.Hint(reading) })
            {
                Assert.False(string.IsNullOrWhiteSpace(text));
                Assert.DoesNotContain("  ", text);
            }
            Assert.EndsWith(".", SpellText.Description(reading));
            Assert.Contains(reading.Form.Noun, SpellText.Name(reading));
        }
        foreach (var verdict in Enum.GetValues<CircleVerdict>())
            Assert.NotEqual(verdict.ToString(), SpellText.Verdict(verdict));
    }

    [Fact]
    public void AHeartWithANeighborThatWouldFuseWithItIsNamedAfterTheFusion()
    {
        var fused = Catalog.Fused.First();
        var (first, second) = fused.Parents!.Value;
        var name = SpellText.Name(Read(SpellCircle.Of(first).With(0, new ArcanaOrb(second))));
        Assert.StartsWith(fused.Name, name);
    }

    // Every base heart alone and with each single orb of either tier, then the random sample
    private static IEnumerable<SpellCircle> HeartsWithEachOrb() =>
        Catalog.Base.SelectMany(heart => Places().Select(orb => SpellCircle.Of(heart).With(0, orb))).Concat(Sample(20));

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    [Fact]
    public void NoDescriptionSaysAThingTwice()
    {
        foreach (var circle in HeartsWithEachOrb())
        {
            var reading = Read(circle);
            var text = SpellText.Description(reading);
            var form = VoxelEngine.Magic.Arcana.Casting.SpellForms.Of(reading.Form.Form);
            foreach (var amount in reading.Traits)
            {
                var verb = form.Verbs.GetValueOrDefault(amount.Trait.Id) ?? amount.Trait.Verb;
                Assert.True(Count(text, verb) <= 1, $"'{text}' says '{verb}' twice");
            }
            Assert.True(Count(text, " that ") <= 1, $"'{text}' strings one clause onto another");
            var self = SpellText.SelfDescription(reading);
            var sentences = self.Split(". ", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(sentences.Length, sentences.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            // On yourself the heart's own traits are what its effect already is: never said again in their own words
            foreach (var own in reading.Heart.Aspect.Ring)
                Assert.DoesNotContain(own.Trait.Self.TrimEnd('.'), self);
        }
    }

    [Fact]
    public void ATraitThatAddsNothingToItsFormIsSaidToAndOnlyWhenTheRingBringsIt()
    {
        var checkedOne = false;
        foreach (var heart in Catalog.Base)
        {
            var idle = VoxelEngine.Magic.Arcana.Casting.SpellForms.Of(heart.Heart.Form).AddsNothing;
            foreach (var traitId in idle)
            {
                var name = Catalog.Traits[traitId].Name;
                Assert.DoesNotContain(name + " adds nothing", SpellText.Description(Read(SpellCircle.Of(heart))));
                foreach (var orb in Catalog.Base.Where(o => o.Ring.Any(t => t.Trait.Id == traitId)))
                {
                    var text = SpellText.Description(Read(SpellCircle.Of(heart).With(0, new ArcanaOrb(orb))));
                    Assert.Contains(name + " adds nothing", text);
                    checkedOne = true;
                }
            }
        }
        Assert.True(checkedOne, "no form declares a trait that adds nothing to it");
    }
}
