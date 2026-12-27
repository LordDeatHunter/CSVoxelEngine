using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Magic;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>What each of the ten traits adds to a spell, on a server's flat world, carried by the ice spikes (a form
/// that has none of them by itself).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TraitRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    [Fact]
    public void EveryTraitRidesOnEveryFormUnderTheCasterCapAndLeavesNothingBehind()
    {
        var (client, mage) = _s.Mage("Mage");
        using var _1 = client;
        mage.Creative = true;
        // Every form, with ring orbs that between them carry every trait there is
        string[] hearts = ["frost", "water", "air", "growth", "storm", "blood", "metal", "fire", "earth", "light",
            "void", "time", "gravity", "mirror", "hunger", "echo", "soul"];
        string[] rings = ["growth", "storm", "blood", "metal", "fire+", "water+", "earth+", "blood+", "frost+", "storm+",
            "void", "time", "gravity", "mirror", "hunger", "echo", "soul", "light+"];
        string[] traits = ["root", "chain", "leech", "stick", "linger", "cloud", "split", "wither", "encase", "skyfall",
            "pull", "lift", "bounce", "repeat", "devour", "phase", "seek", "glow", "blind"];
        var carried = new HashSet<string>();
        Mob? slime = null;
        // Two orbs a circle, so the traits also meet each other; the hearts take turns through the pairs
        for (var turn = 0; turn < 2 * hearts.Length; turn++)
        {
            var heart = hearts[turn % hearts.Length];
            var pair = turn % (rings.Length / 2);
            var ring = $"{rings[pair]},{rings[pair + rings.Length / 2]}";
            var reading = CastingServer.Bind(mage, $"{heart}:{ring},_,_");
            foreach (var trait in traits)
                if (reading.StrengthOf(trait) > 0)
                    carried.Add(trait);
            if (slime == null || slime.IsDead || slime.IsDying || MathF.Abs(slime.Position.X - mage.Position.X - 4f) > 3f)
            {
                _s.ClearMobs();
                _s.Tick();
                slime = _s.Spawn(mage, 4f, size: 6);
            }
            // A held form is held for a few ticks, a thrown one cast again at once
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(CastVerdict.Cast, _s.Cast(mage, slime.SightOrigin));
                _s.Tick(SpellConfig.ChannelTickSeconds);
                var live = _s.Bodies.Count(b => !b.Expired);
                Assert.True(live <= FormFlightConfig.MaxBodiesPerCaster, $"{heart}:{ring} has {live} bodies alive");
            }
        }
        Assert.Equal(traits.Order(), carried.Order());

        mage.Context.Channel.Stop();
        _s.ClearMobs();
        // A spirit lives longest, and where it ends its glow still hangs a while; nothing may keep itself going past that
        var waited = 0f;
        for (; _s.Bodies.Count > 0 && waited < 60f; waited += 0.1f) _s.Tick(0.1);
        Assert.True(_s.Bodies.Count == 0, $"still alive after {waited} s: {string.Join(", ", _s.Bodies.Select(b => b.GetType().Name))}");
    }
}
