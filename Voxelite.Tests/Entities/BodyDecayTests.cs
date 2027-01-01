using System.IO;
using System.Numerics;
using VoxelEngine.Entities;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>A body coming apart, in the C# twin and in the two shaders that must punch the same holes.</summary>
public sealed class BodyDecayTests
{
    [Fact]
    public void ABodyIsWholeAtFirstGoesFromTheTopDownAndIsAllGoneAtLast()
    {
        static BodyDecay At(float dissolve) => new(Vector4.Zero, 0f, dissolve, 10f, 14f, Vector4.Zero);

        for (var noise = 0f; noise < 1f; noise += 0.09f)
            for (var height = 10f; height <= 14f; height += 0.5f)
            {
                Assert.True(At(0f).DepthAt(height, noise) <= 0f);
                Assert.True(At(1f).DepthAt(height, noise) > 0f);
                Assert.True(At(0.5f).DepthAt(height + 0.5f, noise) >= At(0.5f).DepthAt(height, noise));
            }
    }

    [Fact]
    public void ABodyAndItsShadowComeApartByTheSameLines()
    {
        static string Dissolve(string file)
        {
            var text = File.ReadAllText(Path.Combine("assets/shaders", file)).Replace("\r\n", "\n");
            var from = text.IndexOf("const float DissolveRagged", System.StringComparison.Ordinal);
            const string last = "noise * DissolveRagged;\n}";
            return text[from..(text.IndexOf(last, from, System.StringComparison.Ordinal) + last.Length)];
        }

        Assert.Equal(Dissolve("test-fragment.glsl"), Dissolve("shadow-fragment.glsl"));
    }
}
