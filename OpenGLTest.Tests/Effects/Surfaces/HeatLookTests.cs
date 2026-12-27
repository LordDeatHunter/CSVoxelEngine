using System;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Surfaces;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The hot metal look (<see cref="HeatLook"/>): it keeps a sprite's shading (a brighter texel is never the dimmer one), reads as
/// heat whatever the metal, leaves two metals different, and both shaders carry the same block.
/// </summary>
public sealed class HeatLookTests
{
    private static float Brightness(Vector3 c) => Vector3.Dot(c, new Vector3(0.2126f, 0.7152f, 0.0722f));

    [Fact]
    public void ABrighterTexelGlowsBrighterAndEveryTexelGlowsWarm()
    {
        var last = -1f;
        for (var gray = 0f; gray <= 1f; gray += 0.05f)
        {
            var glow = HeatLook.Of(new Vector3(gray), Vector2.Zero, 0f);
            Assert.True(Brightness(glow) >= last, $"gray {gray} is dimmer than the shade below it");
            Assert.True(glow.X > glow.Y && glow.Y > glow.Z, $"gray {gray} is not a color of heat");
            last = Brightness(glow);
        }
    }

    [Fact]
    public void TwoMetalsOfTheSameBrightnessStayDifferent()
    {
        var copper = new Vector3(0.80f, 0.42f, 0.22f);
        var steel = new Vector3(Brightness(copper));
        Assert.NotEqual(HeatLook.Of(copper, Vector2.Zero, 0f), HeatLook.Of(steel, Vector2.Zero, 0f));
    }

    [Fact]
    public void TheWorldAndTheUiShaderCarryTheSameHeatBlock()
    {
        Assert.Equal(Block("test-fragment.glsl"), Block("ui-fragment.glsl"));

        static string Block(string shader)
        {
            var lines = File.ReadAllLines(Path.Combine(TestContent.FindAssetsRoot(), "shaders", shader)).ToList();
            var from = lines.FindIndex(l => l.StartsWith("float HeatShimmer(", StringComparison.Ordinal));
            var look = lines.FindIndex(l => l.StartsWith("vec3 HeatLook(", StringComparison.Ordinal));
            Assert.True(from >= 0 && look > from, $"{shader} has no heat block");
            return string.Join('\n', lines.Skip(from).Take(lines.FindIndex(look, l => l == "}") - from));
        }
    }
}
