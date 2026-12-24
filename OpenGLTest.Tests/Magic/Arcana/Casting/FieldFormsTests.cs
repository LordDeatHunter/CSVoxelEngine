using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Shapes;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// The field forms' own rules, headless: which hearts cast them, the geometry each one acts by (what a pane covers,
/// what a pulse sweeps and how it grows, what a dome holds), how a bolt and a boulder bounce, how a seeking form turns,
/// the shapes they are drawn with (every shape of theirs has a class, draws only finite sprites, a pane loses pieces as
/// it cracks, an anchored shape is never moved by a mirror) and the shattering reaction, which only breaks what the
/// block data says may shatter.
/// </summary>
public sealed class FieldFormsTests
{
    private static readonly string[] FieldForms = ["singularity", "bubble", "slam", "pane", "maw", "pulse", "spirit"];

    private static readonly SpellBodyShape[] FieldShapes =
    [
        SpellBodyShape.Singularity, SpellBodyShape.Bubble, SpellBodyShape.Slam, SpellBodyShape.Pane,
        SpellBodyShape.Maw, SpellBodyShape.Pulse, SpellBodyShape.Spirit, SpellBodyShape.Mote,
    ];

    public FieldFormsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AMawGrazesLivingPlantsButNeverADungeonsRopeOrACobweb()
    {
        Assert.True(MawBody.IsPlant(ContentRegistry.RequireBlock("tall_grass").Id));
        Assert.True(MawBody.IsPlant(ContentRegistry.RequireBlock("fern").Id));
        Assert.False(MawBody.IsPlant(ContentRegistry.RequireBlock("rope").Id), "a maw grazes rope");
        Assert.False(MawBody.IsPlant(ContentRegistry.RequireBlock("cobweb").Id), "a maw grazes cobweb");
    }

    [Fact]
    public void EveryFieldFormIsCastByAHeartOfTheContentAndHasItsOwnClass()
    {
        var hearts = ArcanaRegistry.Catalog.Base.Select(a => a.Heart.Form).ToHashSet();
        foreach (var form in FieldForms)
        {
            Assert.Contains(form, hearts);
            Assert.True(SpellForms.Has(form), $"form '{form}' has no class");
            // None of them is held: they are thrown or set down once a cast
            var heart = ArcanaRegistry.Catalog.Base.First(a => a.Heart.Form == form);
            Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(heart), out var reading, out _));
            Assert.False(SpellForms.Of(form).Channel(reading).IsHeld);
        }
    }

    [Fact]
    public void EveryFieldShapeHasAClassAndDrawsFiniteSprites()
    {
        foreach (var shape in FieldShapes)
        {
            Assert.True(SpellShapes.Known.Contains(shape), $"shape {shape} has no class");
            var sprites = new List<SpellSprite>();
            new SpellShapes().AppendTo(
                [new SpellBodyView(1, 1, new Vector3(3f, 40f, -2f), new Vector3(0f, 0f, 4f), 1.2f, Vector3.One, shape)], 2.5f, Vector3.Zero, sprites);
            Assert.NotEmpty(sprites);
            Assert.All(sprites, s => Assert.True(float.IsFinite(s.Position.X + s.Position.Y + s.Position.Z) && s.Size > 0f));
        }
    }

    [Fact]
    public void APaneShowsOnePieceFewerForEachCrack()
    {
        int Pieces(int cracks)
        {
            var sprites = new List<SpellSprite>();
            new SpellShapes().AppendTo([new SpellBodyView(1, 1, Vector3.Zero, Vector3.UnitX * (1f + cracks), 1.2f, Vector3.One,
                SpellBodyShape.Pane)], 0f, Vector3.UnitX * 8f, sprites);
            return sprites.Count;
        }
        for (var cracks = 1; cracks < FieldFormsConfig.PaneCracks; cracks++)
            Assert.Equal(Pieces(cracks - 1) - 1, Pieces(cracks));
    }

    [Fact]
    public void APaneIsClearerToAnEyeRightBeforeItThanFromAfar()
    {
        float Opacity(float eyeAt)
        {
            var sprites = new List<SpellSprite>();
            new SpellShapes().AppendTo([new SpellBodyView(1, 1, Vector3.Zero, Vector3.UnitX, 1.2f, Vector3.One,
                SpellBodyShape.Pane)], 0f, Vector3.UnitX * eyeAt, sprites);
            return sprites.Max(s => s.Alpha);
        }
        Assert.True(Opacity(0.6f) < Opacity(8f), "a pane at the eye is drawn as opaque as one far off");
        Assert.True(Opacity(0.6f) > 0f, "a pane at the eye vanishes");
    }

    [Fact]
    public void AMirrorMovesABodyByItsVelocityUnlessItsShapeIsAnchored()
    {
        var board = new SpellBodyBoard();
        var flying = new SpellBodyView(1, 1, Vector3.Zero, Vector3.UnitX * 4f, 0.5f, Vector3.One, SpellBodyShape.Pulse);
        var pane = new SpellBodyView(2, 1, Vector3.Zero, Vector3.UnitX * 2f, 0.5f, Vector3.One, SpellBodyShape.Pane);
        board.Mirror([flying, pane]);
        board.Advance(0.5f);
        Assert.True(board.Views[0].Position.X > 0f);
        Assert.Equal(Vector3.Zero, board.Views[1].Position);
    }

    [Fact]
    public void APaneCoversItsFaceButNotPastItsEdgesOrBehindItsThickness()
    {
        var center = new Vector3(0f, 10f, 0f);
        var facing = Vector3.UnitZ;
        Assert.True(PaneBody.Covers(center, facing, 1f, 1f, 0.6f, center + new Vector3(0.8f, -0.8f, 0.2f)));
        Assert.False(PaneBody.Covers(center, facing, 1f, 1f, 0.6f, center + new Vector3(1.3f, 0f, 0f)));
        Assert.False(PaneBody.Covers(center, facing, 1f, 1f, 0.6f, center + new Vector3(0f, 1.3f, 0f)));
        Assert.False(PaneBody.Covers(center, facing, 1f, 1f, 0.6f, center + new Vector3(0f, 0f, 0.5f)));
    }

    [Fact]
    public void APulseGrowsAsItFliesAndSweepsOnlyTheDiskItCrossed()
    {
        var last = 0f;
        for (var t = 0f; t <= 10f; t += 1f)
        {
            var radius = PulseBody.RadiusAt(t, 10f, 3f);
            Assert.True(radius >= last);
            last = radius;
        }
        Assert.Equal(3f, PulseBody.RadiusAt(20f, 10f, 3f), 3);

        var from = Vector3.Zero;
        Assert.True(PulseBody.Sweeps(from, Vector3.UnitZ, 1f, 2f, new Vector3(1.5f, 0f, 0.5f), 0.3f));
        // Off the rim, ahead of the step and behind the start
        Assert.False(PulseBody.Sweeps(from, Vector3.UnitZ, 1f, 2f, new Vector3(3f, 0f, 0.5f), 0.3f));
        Assert.False(PulseBody.Sweeps(from, Vector3.UnitZ, 1f, 2f, new Vector3(0f, 0f, 3f), 0.3f));
        Assert.False(PulseBody.Sweeps(from, Vector3.UnitZ, 1f, 2f, new Vector3(0f, 0f, -2f), 0.3f));
    }

    [Fact]
    public void ABubbleHoldsWhatIsUnderItsDomeAndNothingFarBelowIt()
    {
        var center = new Vector3(0f, 20f, 0f);
        Assert.True(BubbleBody.Holds(center, 3f, center + new Vector3(1f, 1f, 1f)));
        Assert.False(BubbleBody.Holds(center, 3f, center + new Vector3(3f, 1f, 0f)));
        Assert.False(BubbleBody.Holds(center, 3f, center - Vector3.UnitY * 2f));
    }

    [Fact]
    public void ABoltGlancesOffAFaceAtTheAngleItCameIn()
    {
        var incoming = Vector3.Normalize(new Vector3(1f, -1f, 0.3f));
        var normal = Vector3.UnitY;
        var outgoing = BoltBody.Reflect(incoming, normal);
        Assert.Equal(1f, outgoing.Length(), 3);
        Assert.Equal(-Vector3.Dot(incoming, normal), Vector3.Dot(outgoing, normal), 3);
        Assert.Equal(incoming.X, outgoing.X, 3);
    }

    [Fact]
    public void ABoulderReboundsAcrossTheAxisItHitAndLosesSpeed()
    {
        var velocity = new Vector3(3f, -8f, 2f);
        var rebound = BoulderBody.Rebound(velocity, 1);
        Assert.True(rebound.Y > 0f);
        Assert.Equal(MathF.Sign(velocity.X), MathF.Sign(rebound.X));
        Assert.True(rebound.Length() < velocity.Length());
    }

    [Fact]
    public void ASeekingTurnNeverExceedsItsLimitAndArrivesOnceWithinIt()
    {
        var turned = Seeking.Turn(Vector3.UnitX, Vector3.UnitZ, 0.3f);
        Assert.Equal(0.3f, MathF.Acos(Vector3.Dot(turned, Vector3.UnitX)), 3);
        Assert.Equal(1f, turned.Length(), 3);
        Assert.Equal(Vector3.UnitZ, Seeking.Turn(Vector3.UnitX, Vector3.UnitZ, 2f));
        // Straight back still turns, by the limit
        var back = Seeking.Turn(Vector3.UnitX, -Vector3.UnitX, 0.5f);
        Assert.Equal(0.5f, MathF.Acos(Math.Clamp(Vector3.Dot(back, Vector3.UnitX), -1f, 1f)), 3);
    }

    [Fact]
    public void AShatterBreaksOnlyABlockWhoseDataSaysItShatters()
    {
        var shattering = 0;
        for (var id = (ushort)1; id < BlockType.ById.Length; id++)
        {
            if (BlockType.ById[id] is not { } block) continue;
            var broke = StatusEffectBlockRule.TryConvert(id, 0, StatusEffectBlockAction.Shatter, false, out var to, out _);
            Assert.Equal(block.Shatters && !block.Unbreakable, broke);
            if (!broke) continue;
            shattering++;
            Assert.Equal(0, to);
        }
        Assert.True(shattering > 0, "no block shatters");
    }
}
