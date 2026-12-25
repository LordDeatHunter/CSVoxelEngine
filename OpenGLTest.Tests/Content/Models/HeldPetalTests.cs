using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Tests.Magic;
using Xunit;

namespace VoxelEngine.Tests.Content.Models;

/// <summary>A staff's blossom: its petals are the model's own pieces, turn outward about their hinges and open while the
/// body casts, charges or channels.</summary>
public sealed class HeldPetalTests
{
    private const float Frame = 1f / 60f;

    public HeldPetalTests() => TestContent.EnsureLoaded();

    private static HeldModel Blossom => StaffFixture.Staff("living_staff").HeldModel!;

    [Fact]
    public void TheStemAndThePetalsTogetherAreTheWholeModel()
    {
        Assert.NotEmpty(Blossom.Petals);
        Assert.All(Blossom.Petals, petal => Assert.NotEmpty(petal.Part.Cubes));
        Assert.NotEmpty(Blossom.Stem.Cubes);
        Assert.Equal(Blossom.Part.Cubes.Count, Blossom.Stem.Cubes.Count + Blossom.Petals.Sum(p => p.Part.Cubes.Count));
        Assert.Empty(StaffFixture.Staff("crystal_staff").HeldModel!.Petals);
    }

    [Fact]
    public void AnOpeningPetalKeepsItsHingeAndLeansAwayFromTheStaff()
    {
        Assert.True(Matrix4x4.Invert(HeldModel.ToSpriteSpace, out var toModel));
        foreach (var petal in Blossom.Petals)
        {
            Vector3 At(Vector3 point, float share) => Vector3.Transform(
                Vector3.Transform(Vector3.Transform(point, HeldModel.ToSpriteSpace), petal.Opened(share)), toModel);

            var outward = Vector3.Normalize(petal.Hinge with { Y = 0f });
            var above = petal.Hinge + Vector3.UnitY * 0.2f;
            Assert.True(Vector3.Distance(petal.Hinge, At(petal.Hinge, 1f)) < 1e-4f, "the hinge moved");
            Assert.True(Vector3.Distance(above, At(above, 0f)) < 1e-4f, "a closed petal moved");
            Assert.True(Vector3.Dot(At(above, 0.5f) - above, outward) > 0f, "the petal turns inward");
            Assert.True(Vector3.Dot(At(above, 1f) - At(above, 0.5f), outward) > 0f, "the petal stops opening halfway");
        }
    }

    [Fact]
    public void TheBlossomOpensForACastAndStaysOpenWhileChargingOrChanneling()
    {
        static void Run(PlayerModel body, float seconds)
        {
            for (var t = 0f; t < seconds; t += Frame) body.Update(Frame, 0f);
        }

        var model = new PlayerModel { HoldingItem = true };
        Run(model, 0.5f);
        Assert.Equal(0f, model.BlossomOpen);

        model.Cast();
        Run(model, PlayerModel.CastDuration * 0.6f);
        var cast = model.BlossomOpen;
        Assert.True(cast > 0.1f);
        Run(model, 2f);
        Assert.True(model.BlossomOpen < 0.05f);

        model.ChargingSpell = true;
        Run(model, 2f);
        Assert.True(model.BlossomOpen > 0.9f);
        model.ChargingSpell = false;
        model.Channeling = true;
        Run(model, 1f);
        Assert.True(model.BlossomOpen > 0.9f);
        model.Channeling = false;
        Run(model, 2f);
        Assert.True(model.BlossomOpen < 0.05f);
    }
}
