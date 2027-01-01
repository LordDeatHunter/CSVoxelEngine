using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>The spell circle's rules over the shipped aspects (<see cref="CircleCompiler"/>, <see
/// cref="RingReactions"/>, <see cref="CircleKey"/>, <see cref="SpellText"/>).</summary>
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
}
