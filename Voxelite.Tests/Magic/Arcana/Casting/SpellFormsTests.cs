using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>The cast frame's registries (<see cref="SpellForms"/>, <see cref="SpellTraits"/>).</summary>
public sealed class SpellFormsTests
{
    public SpellFormsTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static IEnumerable<SpellReading> Hearts()
    {
        foreach (var aspect in Catalog.Base)
        {
            Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(aspect), out var reading, out _));
            yield return reading;
        }
    }

    [Fact]
    public void EveryHeartCastsItsOwnFormOrThePlainBolt()
    {
        var own = 0;
        foreach (var reading in Hearts())
        {
            var form = SpellForms.Of(reading.Form.Form);
            if (SpellForms.Has(reading.Form.Form))
            {
                own++;
                Assert.Equal(reading.Form.Form, form.Id);
            }
            else
            {
                Assert.Same(SpellForms.Fallback, form);
            }
        }
        Assert.True(own > 0, "no heart has a form of its own");
        // The fallback is no form a heart can ask for by name
        Assert.DoesNotContain(SpellForms.Fallback.Id, SpellForms.Ids);
        Assert.All(SpellForms.Ids, id => Assert.Equal(id, SpellForms.Of(id).Id));
    }

    [Fact]
    public void SpellBodiesRoundTripAndOnlyTheNearOnesAreSent()
    {
        var bodies = new List<SpellBodyView>
        {
            new(7, 3, new Vector3(1.5f, 20.25f, -3f), new Vector3(0f, -4f, 12f), 0.5f, new Vector3(1f, 0.5f, 0f)),
            new(8, 1, new Vector3(-100f, 0f, 2f), Vector3.Zero, 1.25f, new Vector3(0f, 0f, 1f), SpellBodyShape.Bubble),
        };
        using var writer = new PacketWriter(NetMessage.SpellBodies);
        SpellBodiesCodec.Write(writer, bodies);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.SpellBodies, reader.Message);
        var read = new List<SpellBodyView>();
        SpellBodiesCodec.Read(reader, read);

        Assert.Equal(bodies.Count, read.Count);
        for (var i = 0; i < bodies.Count; i++)
        {
            Assert.Equal(bodies[i] with { ColorSrgb = default }, read[i] with { ColorSrgb = default });
            Assert.True(Vector3.Distance(bodies[i].ColorSrgb, read[i].ColorSrgb) < 0.01f);
        }

        var near = new List<SpellBodyView>();
        SpellBodiesCodec.SelectFor(bodies, bodies[0].Position, near);
        Assert.Contains(bodies[0], near);
        var far = bodies[0].Position + new Vector3(CircleCastConfig.BodyNetRangeBlocks * 2f, 0f, 0f);
        SpellBodiesCodec.SelectFor(bodies, far, near);
        Assert.DoesNotContain(bodies[0], near);
    }
}
