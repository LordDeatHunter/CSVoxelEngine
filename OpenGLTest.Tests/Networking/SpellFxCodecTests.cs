using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The spell effect frame (<see cref="SpellFxCodec"/>).</summary>
public sealed class SpellFxCodecTests
{
    private static readonly Vector3 Color = new(1f, 0.4f, 0.2f);

    private static List<SpellFx> RoundTrip(params SpellFx[] effects)
    {
        using var writer = new PacketWriter(NetMessage.SpellFx);
        SpellFxCodec.Write(writer, effects);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.SpellFx, reader.Message);
        var read = new List<SpellFx>();
        SpellFxCodec.Read(reader, read);
        return read;
    }

    [Fact]
    public void EveryKindRoundTripsWhatAClientDraws()
    {
        SpellFx[] sent =
        [
            SpellFx.Bolt(new Vector3(1f, 2f, 3f), Vector3.UnitX, 24f, 18f, Color, exceptPlayerId: 7, casterId: 7),
            SpellFx.Line(new Vector3(-4f, 0f, 9f), new Vector3(6f, 1f, 9f), Color),
            SpellFx.Ring(new Vector3(0f, 70f, 0f), 4.5f, Color, exceptPlayerId: 3),
            SpellFx.Impact(new Vector3(8f, 8f, 8f), Color),
            SpellFx.Cast(new Vector3(2f, 64f, 2f), fizzled: true, Color),
        ];

        var read = RoundTrip(sent);

        Assert.Equal(sent.Length, read.Count);
        for (var i = 0; i < sent.Length; i++)
        {
            Assert.Equal(sent[i].Kind, read[i].Kind);
            Assert.Equal(sent[i].From, read[i].From);
            Assert.Equal(sent[i].To, read[i].To);
            Assert.Equal(sent[i].Size, read[i].Size);
            Assert.Equal(sent[i].Speed, read[i].Speed);
            // A color travels as three bytes
            Assert.True(Vector3.Distance(sent[i].ColorSrgb, read[i].ColorSrgb) < 0.01f);
            Assert.Equal(0, read[i].ExceptPlayerId);
            // Whose staff it leaves does travel: the receiver starts it at that player's drawn tip
            Assert.Equal(sent[i].CasterId, read[i].CasterId);
        }
    }

    public static TheoryData<string, SpellFx> Hostile => new()
    {
        { "non-finite point", SpellFx.Impact(new Vector3(float.NaN, 0f, 0f), Color) },
        { "infinite end", SpellFx.Line(Vector3.Zero, new Vector3(0f, float.PositiveInfinity, 0f), Color) },
        { "huge ring", SpellFx.Ring(Vector3.Zero, SpellFxCodec.MaxMagnitude * 2f, Color) },
        { "negative ring", SpellFx.Ring(Vector3.Zero, -1f, Color) },
        { "non-finite speed", SpellFx.Bolt(Vector3.Zero, Vector3.UnitX, float.NaN, 10f, Color) },
        { "unknown kind", new SpellFx((SpellFxKind)200, Vector3.Zero, Vector3.Zero, 0f, 0f, Color) },
    };

    [Theory]
    [MemberData(nameof(Hostile))]
    public void AHostileEffectIsRefused(string what, SpellFx fx)
    {
        Assert.False(string.IsNullOrEmpty(what));
        Assert.Throws<InvalidDataException>(() => RoundTrip(fx));
    }
}
