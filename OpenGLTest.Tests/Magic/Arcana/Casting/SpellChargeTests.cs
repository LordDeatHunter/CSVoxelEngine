using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Arcana.Casting.Shapes;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// Charging's rules and the wire forms that carry it, with no world: a tap is the plain cast, a hold fills evenly to
/// full and no further, a charged spell is stronger and larger but never cheaper for what it does, a caster is never
/// charged past what it can pay, a held form does not charge; a charge and a jet round-trip in the staff look, the
/// two charge intents round-trip, and every shape a body can have has a class that draws it and a strip to draw with.
/// </summary>
public sealed class SpellChargeTests
{
    public SpellChargeTests() => TestContent.EnsureLoaded();

    private static SpellReading Reading(string circle)
    {
        Assert.True(SpellCircle.TryParse(circle, out var parsed));
        Assert.True(CircleCompiler.TryCompile(parsed, out var reading, out _));
        return reading;
    }

    [Fact]
    public void ATapIsNoChargeAndAHoldFillsEvenlyToFull()
    {
        Assert.Equal(0f, SpellCharge.LevelOf(0.0));
        Assert.Equal(0f, SpellCharge.LevelOf(SpellChargeConfig.TapSeconds));
        Assert.Equal(1f, SpellCharge.LevelOf(SpellChargeConfig.FullSeconds));
        Assert.Equal(1f, SpellCharge.LevelOf(SpellChargeConfig.FullSeconds * 10));
        var last = 0f;
        for (var t = SpellChargeConfig.TapSeconds; t <= SpellChargeConfig.FullSeconds; t += 0.05f)
        {
            var level = SpellCharge.LevelOf(t);
            Assert.True(level >= last);
            last = level;
        }
    }

    [Fact]
    public void AChargedSpellIsStrongerAndLargerButNeverCheaperForWhatItDoes()
    {
        var plain = Reading("frost:_,_,_,_");
        var last = plain;
        for (var level = 0.1f; level <= 1.001f; level += 0.1f)
        {
            var charged = SpellCharge.Charged(plain, level);
            Assert.True(charged.Power > last.Power && charged.Size > last.Size && charged.Reach >= last.Reach);
            Assert.True(charged.Cost > last.Cost);
            // Power per mana only ever falls: a charge is a choice, not a free gain
            Assert.True(charged.Power / charged.Cost <= plain.Power / plain.Cost + 1e-4f, $"level {level} is a bargain");
            // And it is the same spell: the same key, so it is discovered and named once
            Assert.Equal(plain.Key, charged.Key);
            last = charged;
        }
        Assert.Same(plain, SpellCharge.Charged(plain, 0f));
    }

    [Fact]
    public void AHeldFormDoesNotChargeAndABloodSpellPaysItsChargeInHealth()
    {
        var jet = Reading("water:_,_,_,_");
        Assert.False(jet.Chargeable);
        Assert.Same(jet, SpellCharge.Charged(jet, 1f));

        var lance = Reading("blood:_,_,_,_");
        Assert.True(lance.PaysWithHealth);
        Assert.True(SpellCharge.Charged(lance, 1f).HealthCost > lance.HealthCost);
    }

    [Fact]
    public void ACasterIsChargedOnlyAsFarAsItCanPay()
    {
        var reading = Reading("frost:_,_,_,_");
        var health = new PlayerHealth();
        health.Mana.Restore(1000f);
        // Drained to just over the plain price, no charge is affordable; a creative caster pays nothing
        health.Mana.TrySpend(health.Mana.Current - reading.ManaCost - 0.5f, false);
        var affordable = SpellCharge.Affordable(reading, health, creative: false, 1f);
        Assert.True(affordable < 0.2f, $"a caster with the plain price was charged to {affordable}");
        Assert.True(SpellCharge.Charged(reading, affordable).ManaCost <= health.Mana.Current + 1e-3f);
        Assert.Equal(1f, SpellCharge.Affordable(reading, health, creative: true, 1f));

        // Blood never charges a caster to death
        var lance = Reading("blood:_,_,_,_");
        var weak = new PlayerHealth();
        weak.TakeDamage(weak.Health - (int)lance.HealthCost - 2);
        var level = SpellCharge.Affordable(lance, weak, creative: false, 1f);
        Assert.True(SpellCharge.Charged(lance, level).HealthCost < weak.Health);
    }

    [Fact]
    public void TheOrbsOfAChargeTurnFasterTheFullerItIs()
    {
        var last = ChargeOrbs.TurnsPerSecond(0f);
        Assert.True(last > 0f);
        for (var level = 0.1f; level <= 1.001f; level += 0.1f)
        {
            var turns = ChargeOrbs.TurnsPerSecond(level);
            Assert.True(turns > last);
            last = turns;
        }
        // One orb for the heart and one per active ring aspect, never fewer than two, in the spell's colors
        var plain = ChargeLook.Of(Reading("frost:_,_,_,_"));
        var ringed = ChargeLook.Of(Reading("frost:fire,air,_,_"));
        Assert.True(plain.Orbs >= 2 && ringed.Orbs > plain.Orbs && ringed.Orbs <= SpellChargeConfig.MaxOrbs);
        Assert.True(Vector3.Distance(plain.ColorSrgb, SpellLook.ColorOf(Reading("frost:_,_,_,_"))) < 1e-4f);
    }

    [Fact]
    public void AStaffLookRoundTripsItsChargeAndAJetAndRefusesTooManyOrbs()
    {
        var jet = SpellForms.Of("jet").Channel(Reading("water:_,_,_,_"));
        Assert.Equal(ChannelForm.Jet, jet.Form);
        var looks = new[]
        {
            new StaffLook(null, default),
            new StaffLook(new Vector3(1f, 0f, 0f), jet),
            new StaffLook(null, default) { Charge = new ChargeLook(3, new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f), 0.6f) },
        };
        foreach (var look in looks)
        {
            using var writer = new PacketWriter(NetMessage.PlayerList);
            StaffLookCodec.Write(writer, look);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.PlayerList, reader.Message);
            var read = StaffLookCodec.Read(reader);
            Assert.Equal(look.Channel.Form, read.Channel.Form);
            Assert.Equal(look.Channel.Spread, read.Channel.Spread);
            Assert.Equal(look.Charge.Orbs, read.Charge.Orbs);
            Assert.True(Vector3.Distance(look.Charge.ColorSrgb, read.Charge.ColorSrgb) < 0.01f);
            Assert.True(Vector3.Distance(look.Charge.AccentSrgb, read.Charge.AccentSrgb) < 0.01f);
            Assert.InRange(read.Charge.Level, look.Charge.Level - 0.01f, look.Charge.Level + 0.01f);
        }

        using var bad = new PacketWriter(NetMessage.PlayerList);
        StaffLookCodec.Write(bad, new StaffLook(null, default)
        {
            Charge = new ChargeLook((byte)(SpellChargeConfig.MaxOrbs + 1), Vector3.One, Vector3.One, 1f),
        });
        using var badReader = new PacketReader(bad.ToArray());
        Assert.Equal(NetMessage.PlayerList, badReader.Message);
        Assert.Throws<InvalidDataException>(() => StaffLookCodec.Read(badReader));
    }

    [Fact]
    public void TheChargeIntentsRoundTripWithTheirSlot()
    {
        foreach (var intent in new[]
                 {
                     WorldIntent.ChargeStart(new Vector3(1f, 2f, 3f), Vector3.UnitX, 2),
                     WorldIntent.ChargeRelease(new Vector3(1f, 2f, 3f), Vector3.UnitZ, 1),
                 })
        {
            using var writer = new PacketWriter(NetMessage.WorldIntent);
            WorldIntentCodec.Write(writer, 9, intent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            Assert.Equal(intent, WorldIntentCodec.Read(reader, out var seq));
            Assert.Equal(9, seq);
        }
    }

    [Fact]
    public void EveryShapeABodyCanHaveIsDrawnAndEveryShapeStripLoads()
    {
        var drawn = SpellShapes.Known.ToHashSet();
        foreach (var shape in System.Enum.GetValues<SpellBodyShape>())
        {
            if (shape == SpellBodyShape.Sprite) continue;
            // forms-a holds the values below 20
            if ((byte)shape < 20) Assert.Contains(shape, drawn);
        }

        var strips = new SpellStripSet(ArcanaRegistry.Catalog);
        for (var i = 0; i < ShapeStrips.Names.Length; i++)
        {
            var strip = strips.Body((byte)(ShapeStrips.First + i));
            Assert.True(strip.Frames > 0, $"shape_{ShapeStrips.Names[i]} did not load");
            Assert.True(strip.LayerAt(0f) >= 0);
        }
        // An aspect's sprite byte never reaches the shapes' range
        Assert.True(ArcanaRegistry.Catalog.Base.Count < ShapeStrips.First);
    }

    [Fact]
    public void AShapeDrawsABodyWithItsOwnColorAndNothingForAShapelessOne()
    {
        var shapes = new SpellShapes();
        var sprites = new System.Collections.Generic.List<SpellSprite>();
        var color = new Vector3(0.2f, 0.6f, 1f);
        var views = new[]
        {
            new SpellBodyView(1, 3, new Vector3(0f, 5f, 0f), Vector3.UnitX * FormFlightConfig.HeadingScale, 0.75f, color, SpellBodyShape.Spike),
            new SpellBodyView(2, 3, new Vector3(4f, 5f, 0f), Vector3.UnitX * 30f, 0.2f, color, SpellBodyShape.Sprite),
        };
        // First seen, a spike has not risen yet; a moment later it stands along its axis in the spell's color
        shapes.AppendTo(views, 10f, sprites);
        sprites.Clear();
        shapes.AppendTo(views, 10.5f, sprites);
        var spike = Assert.Single(sprites);
        Assert.True(spike.Axis.Y > 0.5f, "a risen spike does not stand up");
        Assert.True(Vector3.Distance(spike.TintSrgb, ShapeStrips.Tint(color)) < 1e-4f);
        Assert.True(spike.Position.Y > 5f);
    }
}
