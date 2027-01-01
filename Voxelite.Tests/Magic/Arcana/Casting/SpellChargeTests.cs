using System.IO;
using System.Numerics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>Charging's rules and the wire forms that carry it, with no world.</summary>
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
}
