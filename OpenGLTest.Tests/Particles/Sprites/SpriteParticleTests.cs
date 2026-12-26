using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.Particles.Sprites;

/// <summary>
/// The sprite particles (<see cref="SpriteParticleSystem"/>): every kind's strip is whole and can be drawn at any moment of a
/// life, a bad kind is refused by name, the live and held stores stay bounded, a held sprite lasts one frame, a called
/// particle closes in on its center, and content names a particle of either system.
/// </summary>
public sealed class SpriteParticleTests
{
    private const float Dt = 1f / 60f;

    public SpriteParticleTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryKindShowsALayerOfItsOwnStripThroughItsWholeLife()
    {
        var strips = new SpriteParticleStrips(SpriteParticleRegistry.All);
        Assert.Equal(SpriteParticleRegistry.All.Sum(kind => kind.Frames), strips.Layers.Count);
        Assert.All(strips.Layers, layer => Assert.Equal(SpriteStripLayers.FrameSize * SpriteStripLayers.FrameSize * 4, layer.Length));

        foreach (var kind in SpriteParticleRegistry.All)
        {
            var system = new SpriteParticleSystem();
            system.Puff(kind.Name, Vector3.Zero, 1, 0f, random: new Random(3));
            var frames = 0;
            var last = -1;
            while (system.Sprites() is { Count: 1 } drawn)
            {
                var strip = strips.StripOf(drawn[0]);
                var layer = strip.LayerAt(drawn[0].Age);
                Assert.InRange(layer, strip.FirstLayer, strip.FirstLayer + kind.Frames - 1);
                Assert.Equal(kind.Additive, strip.Additive);
                if (layer != last) frames++;
                last = layer;
                system.Update(1f / 240f);
            }
            // A strip that plays once shows every frame, in order, over the life
            if (!kind.Loops) Assert.Equal(kind.Frames, frames);
        }
    }

    [Theory]
    [InlineData("""{ "life": [1, 2] }""", 32, 16)]
    [InlineData("""{ "blend": "shiny", "life": [1, 2] }""", 32, 16)]
    [InlineData("""{ "blend": "solid" }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [2, 1] }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2], "loop": true }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2], "secondsPerFrame": 0.1 }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2], "alpha": 0 }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2], "fadeIn": 0.6, "fadeOut": 0.6 }""", 32, 16)]
    [InlineData("""{ "blend": "additive", "life": [1, 2], "lit": true }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2], "tints": ["red"] }""", 32, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2] }""", 40, 16)]
    [InlineData("""{ "blend": "solid", "life": [1, 2] }""", 40, 20)]
    public void AKindWithABadFieldOrStripIsRefusedByFile(string json, int width, int height)
    {
        var definition = System.Text.Json.JsonSerializer.Deserialize<SpriteParticleDefinition>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var error = Assert.Throws<InvalidOperationException>(() =>
            SpriteParticleRegistry.Build(0, "x", definition, "x.png", width, height, "particles/x.json"));
        Assert.Contains("particles/x.json", error.Message);
    }

    [Fact]
    public void TheOldestParticleGivesWayAndHeldSpritesLastOneFrame()
    {
        var system = new SpriteParticleSystem();
        system.Puff("soul_mote", new Vector3(500f, 0f, 0f), 1, 0f);
        system.Puff("soul_mote", Vector3.Zero, ParticleConfig.SpriteParticleMax, 1f);
        Assert.Equal(ParticleConfig.SpriteParticleMax, system.Particles.Count);
        Assert.DoesNotContain(system.Particles, p => p.Position.X > 100f);

        for (var i = 0; i < ParticleConfig.SpriteParticleHeldMax + 20; i++)
            system.Show("ritual_rune", Vector3.Zero, i, 1f);
        Assert.Equal(ParticleConfig.SpriteParticleHeldMax, system.HeldCount);
        system.Update(0f);
        Assert.Equal(0, system.HeldCount);
        Assert.Equal(ParticleConfig.SpriteParticleMax, system.Particles.Count);
    }

    [Fact]
    public void ACalledParticleOnlyEverClosesInAndEndsAtItsCenter()
    {
        var center = new Vector3(4f, 40f, -7f);
        var system = new SpriteParticleSystem();
        system.Draw("bone_dust", new SpiralPath(center, 8f, 0.1f, 2f, 0.5f, 1f, 0.8f), new Random(5));
        var before = float.MaxValue;
        while (system.Particles.Count == 1)
        {
            var flat = system.Particles[0].Position - center;
            var radius = new Vector2(flat.X, flat.Z).Length();
            Assert.True(radius <= before + 1e-3f, "a called particle drifted away");
            before = radius;
            system.Update(Dt);
        }
        Assert.True(before < 1f, "it died on the way");
    }

    [Fact]
    public void DarknessDimsMatterButNotLight()
    {
        var system = new SpriteParticleSystem { BrightnessAt = _ => 0.4f };
        system.Puff("flint_chip", Vector3.Zero, 1, 0f);
        system.Puff("soul_mote", Vector3.Zero, 1, 0f);
        Assert.True(system.Particles[0].Tint.Y < 1f);
        Assert.Equal(1f, system.Particles[1].Tint.Y);
    }

    [Fact]
    public void ContentNamesAParticleOfEitherSystemAndEveryCaveMoteExists()
    {
        Assert.True(ParticleLook.TryParse("Ember", out var ember));
        Assert.Equal((ParticleLook)FireParticleKind.Ember, ember);
        Assert.True(ParticleLook.TryParse("Static_Arc", out var arc));
        Assert.Equal(ParticleLook.OfSprite("static_arc"), arc);
        foreach (var bad in new[] { null, "", "3", "fireworks" })
            Assert.False(ParticleLook.TryParse(bad, out _));

        foreach (var biome in Enum.GetValues<CaveBiome>())
            if (CaveClimate.Motes(biome).Kind is { Sprite: { } sprite })
                Assert.NotNull(SpriteParticleRegistry.TryGet(sprite));
    }
}
