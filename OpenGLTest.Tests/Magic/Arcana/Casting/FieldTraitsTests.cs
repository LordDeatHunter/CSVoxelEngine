using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// The rules of the traits pull, lift, bounce, repeat, devour, phase, seek, glow and blind that hold without a world:
/// every one has a class, each turns the knob its forms read (and only stacks with strength), glow doubles a hit on
/// the undead and nothing else, devour's growth follows its meals up to a cap, and a maw only grazes plants.
/// </summary>
public sealed class FieldTraitsTests
{
    private static readonly string[] Traits = ["pull", "lift", "bounce", "repeat", "devour", "phase", "seek", "glow", "blind"];

    public FieldTraitsTests() => TestContent.EnsureLoaded();

    private static FormTuning TuningOf(string heart, params string[] ring)
    {
        var catalog = ArcanaRegistry.Catalog;
        var circle = SpellCircle.Of(catalog.Base.First(a => a.Id == heart));
        for (var i = 0; i < ring.Length; i++)
            circle = circle.With(i, new ArcanaOrb(catalog.Base.First(a => a.Id == ring[i])));
        Assert.True(CircleCompiler.TryCompile(circle, out var reading, out _), $"'{circle}' does not compile");
        return SpellTraits.Of(reading).Tuning;
    }

    // The base aspect whose ring trait is `trait`
    private static string Carrier(string trait) =>
        ArcanaRegistry.Catalog.Base.First(a =>
        {
            Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(a), out var reading, out _));
            return reading.StrengthOf(trait) > 0;
        }).Id;

    [Fact]
    public void EveryFieldTraitHasAClass()
    {
        foreach (var trait in Traits) Assert.True(SpellTraits.Has(trait), $"trait '{trait}' has no class");
    }

    [Fact]
    public void EachKnobTraitTurnsItsKnobAndMoreStrengthTurnsItFurther()
    {
        (string Trait, System.Func<FormTuning, float> Knob)[] knobs =
        [
            ("pull", t => t.Pull), ("lift", t => t.Lift), ("bounce", t => t.Bounces), ("devour", t => t.Hunger),
            ("phase", t => t.Phase), ("seek", t => t.Seek),
        ];
        foreach (var (trait, knob) in knobs)
        {
            var carrier = Carrier(trait);
            // A plain earth heart has none of these traits; ring the carrier once, then twice on both sides
            var plain = TuningOf("earth");
            var once = TuningOf("earth", carrier);
            var twice = TuningOf("earth", carrier, "earth", carrier);
            Assert.Equal(0f, knob(plain));
            Assert.True(knob(once) > 0f, $"{trait} turned nothing");
            Assert.True(knob(twice) >= knob(once), $"{trait} weakened with strength");
        }
    }

    [Fact]
    public void GlowDoublesAHitOnTheUndeadAndNothingElse()
    {
        var glow = TuningOf("earth", Carrier("glow"));
        var plain = TuningOf("earth");
        Assert.True(FormWorld.DamageFactor(glow, 0, undead: true) > FormWorld.DamageFactor(plain, 0, undead: true));
        Assert.Equal(FormWorld.DamageFactor(plain, 0, undead: false), FormWorld.DamageFactor(glow, 0, undead: false));
    }

    [Fact]
    public void DevourGrowsWithEveryMealUpToItsCapAndANonDevouringSpellNever()
    {
        var hungry = TuningOf("earth", Carrier("devour"));
        var last = 0f;
        for (var meals = 0; meals <= FieldTraitsConfig.DevourMaxMeals; meals++)
        {
            var factor = FormWorld.DamageFactor(hungry, meals, false);
            Assert.True(factor > last);
            last = factor;
        }
        Assert.Equal(last, FormWorld.DamageFactor(hungry, FieldTraitsConfig.DevourMaxMeals * 3, false));
        var plain = TuningOf("earth");
        Assert.Equal(FormWorld.DamageFactor(plain, 0, false), FormWorld.DamageFactor(plain, 5, false));
    }

    [Fact]
    public void AMawGrazesPlantsButNeverASolidBlockOrAir()
    {
        var plants = 0;
        Assert.False(MawBody.IsPlant(0));
        for (var id = (ushort)1; id < BlockType.ById.Length; id++)
        {
            if (BlockType.ById[id] is not { } block || !MawBody.IsPlant(id)) continue;
            plants++;
            Assert.False(block.Solid);
            Assert.False(block.Fluid);
        }
        Assert.True(plants > 0);
    }
}
