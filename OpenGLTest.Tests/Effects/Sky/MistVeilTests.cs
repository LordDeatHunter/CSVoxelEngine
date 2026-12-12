using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using Xunit;

namespace VoxelEngine.Tests.Effects.Sky;

/// <summary>
/// The uniform veil of the mist pass (<see cref="MistVeil"/>, <see cref="Mist.VeilAmount"/>, <see cref="Mist.Compose"/>,
/// twins of <c>mist-fragment.glsl</c>): it thickens with distance up to its cap, sources add up, and the pass's one
/// composed output blends exactly like the mist and then the veil.
/// </summary>
public sealed class MistVeilTests
{
    private static readonly MistVeil Veil = new(0.3f, new Vector3(0.8f, 0.82f, 0.9f), 0.9f);

    [Fact]
    public void TheVeilThickensWithDistanceUpToItsCap()
    {
        Assert.Equal(0f, Mist.VeilAmount(0f, Veil));
        var previous = 0f;
        for (var d = 1f; d <= 2000f; d *= 1.5f)
        {
            var amount = Mist.VeilAmount(d, Veil);
            Assert.True(amount > previous || amount >= Veil.MaxAmount - 1e-5f);
            Assert.True(amount <= Veil.MaxAmount + 1e-6f);
            previous = amount;
        }

        Assert.Equal(Veil.MaxAmount, Mist.VeilAmount(2000f, Veil), 4);
    }

    [Fact]
    public void NoVeilTakesNothing()
    {
        Assert.False(MistVeil.None.Visible);
        Assert.Equal(0f, Mist.VeilAmount(500f, MistVeil.None));
    }

    [Fact]
    public void AddingNothingLeavesAVeilAsItWasAndSourcesAddUp()
    {
        Assert.Equal(Veil, Veil.Plus(MistVeil.None));
        Assert.Equal(Veil, MistVeil.None.Plus(Veil));

        var other = new MistVeil(0.1f, new Vector3(0.2f, 0.2f, 0.2f), 0.5f);
        var both = Veil.Plus(other);
        Assert.Equal(Veil.Density + other.Density, both.Density, 5);
        Assert.Equal(MathF.Max(Veil.MaxAmount, other.MaxAmount), both.MaxAmount);
        // The color lies between the two, nearer the denser source
        Assert.True(Vector3.Distance(both.Color, Veil.Color) < Vector3.Distance(both.Color, other.Color));
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.4f, 0f)]
    [InlineData(0f, 0.7f)]
    [InlineData(0.3f, 0.6f)]
    [InlineData(0.94f, 0.96f)]
    public void TheComposedOutputBlendsLikeTheMistThenTheVeil(float mistAmount, float veilAmount)
    {
        var mistColor = new Vector3(0.6f, 0.5f, 0.4f);
        var veilColor = new Vector3(0.9f, 0.9f, 0.95f);
        var (color, amount) = Mist.Compose(mistColor, mistAmount, veilColor, veilAmount);
        foreach (var scene in new[] { Vector3.Zero, Vector3.One, new Vector3(0.1f, 0.7f, 2.5f) })
        {
            var sequential = Vector3.Lerp(Vector3.Lerp(scene, mistColor, mistAmount), veilColor, veilAmount);
            var composed = Vector3.Lerp(scene, color, amount);
            Assert.True(Vector3.Distance(sequential, composed) < 1e-4f, $"{sequential} vs {composed}");
        }
    }
}
