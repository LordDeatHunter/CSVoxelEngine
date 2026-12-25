using System;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;
using Xunit;

namespace VoxelEngine.Tests.Graphics.Vulkan;

/// <summary>The uniform values a program keeps for the Vulkan renderer.</summary>
public sealed class GlProgramTests
{
    private const string Source = """
        #version 460 core
        uniform float uA;
        uniform float uB;
        uniform sampler2D uTex;
        out vec4 oColor;
        void main() { oColor = texture(uTex, vec2(uA, uB)); }
        """;

    private static GlProgram Program(int id) => new(id, GlslTranslator.Translate([Source], false));

    private static float Read(GlProgram program, string name) =>
        BitConverter.ToSingle(program.Values.Bytes, Array.Find(program.Interface.Uniforms, u => u.Name == name)!.Offset);

    [Fact]
    public void AWriteReachesItsOwnUniformOnly()
    {
        var program = Program(1);
        program.Set(program.LocationOf("uB"), 2f);

        Assert.Equal(0f, Read(program, "uA"));
        Assert.Equal(2f, Read(program, "uB"));
    }

    [Fact]
    public void AnotherProgramsLocationIsIgnored()
    {
        var (first, second) = (Program(1), Program(2));
        second.Set(first.LocationOf("uA"), 5f);
        second.Set(-1, 5f);

        Assert.Equal(0f, Read(second, "uA"));
        Assert.Equal(0f, Read(second, "uB"));
    }

    [Fact]
    public void OnlyAChangedValueIsCopiedToTheGpuAgain()
    {
        var program = Program(1);
        program.Set(program.LocationOf("uA"), 1f);
        program.Values.Dirty = false;

        program.Set(program.LocationOf("uA"), 1f);
        Assert.False(program.Values.Dirty);
        program.Set(program.LocationOf("uA"), 3f);
        Assert.True(program.Values.Dirty);
    }

    [Fact]
    public void ASamplerTakesATextureUnitInsteadOfAPlaceInTheBlock()
    {
        var program = Program(1);
        var before = (byte[])program.Values.Bytes.Clone();
        program.Set(program.LocationOf("uTex"), 7);

        Assert.Equal(7, program.Units[0][0]);
        Assert.Equal(before, program.Values.Bytes);
    }
}
