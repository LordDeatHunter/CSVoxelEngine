using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Silk.NET.Shaderc;
using VoxelEngine.Graphics;
using VoxelEngine.Graphics.Vulkan.Shaders;
using Xunit;

namespace VoxelEngine.Tests.Graphics.Vulkan;

/// <summary>The rewrite that lets the Vulkan renderer build from the OpenGL shader files.</summary>
public sealed class GlslTranslatorTests
{
    private const string Vertex = """
        #version 460 core
        layout (location = 0) in vec3 aPos;
        uniform mat4 uMvp;
        uniform vec3 uTint;
        uniform float uTime;
        out vec2 vUv;
        out vec3 vColor;
        void main() { gl_Position = uMvp * vec4(aPos, 1.0); vUv = aPos.xy * uTime; vColor = uTint; }
        """;

    // Declares what it shares with the vertex stage in another order, and more
    private const string Fragment = """
        #version 460 core
        in vec3 vColor;
        in vec2 vUv;
        uniform float uLevels[3];
        uniform float uTime;
        uniform vec3 uTint;
        uniform sampler2D uTex;
        out vec4 oColor;
        void main() { oColor = texture(uTex, vUv) * vec4(vColor * uTint, uLevels[1] * uTime); }
        """;

    private static string BlockOf(string source, string name) =>
        Regex.Match(source, $@"uniform {name} \{{.*?\}};", RegexOptions.Singleline).Value;

    [Fact]
    public void EveryStageSeesTheSameUniformBlock()
    {
        var program = GlslTranslator.Translate([Vertex, Fragment], true);

        foreach (var name in new[] { "GlUniforms", "GlUniformArrays" })
        {
            Assert.NotEmpty(BlockOf(program.Sources[0], name));
            Assert.Equal(BlockOf(program.Sources[0], name), BlockOf(program.Sources[1], name));
        }
        Assert.Equal(["uLevels", "uMvp", "uTime", "uTint"], program.Uniforms.Select(u => u.Name).Order());
    }

    [Fact]
    public void UniformsNeitherOverlapNorBreakStd140()
    {
        var program = GlslTranslator.Translate([Vertex, Fragment], true);

        foreach (var block in program.Uniforms.GroupBy(u => u.IsArray))
        {
            var end = 0;
            foreach (var uniform in block.OrderBy(u => u.Offset))
            {
                Assert.True(uniform.Offset >= end, uniform.Name);
                if (uniform.IsArray || uniform.Type is GlslType.Vec3 or GlslType.Vec4 or GlslType.Mat4) Assert.Equal(0, uniform.Offset % 16);
                if (uniform.IsArray) Assert.Equal(0, uniform.Stride % 16);
                end = uniform.Offset + uniform.Stride * int.Max(1, uniform.Count);
            }
            Assert.True((block.Key ? program.ArrayBytes : program.ValueBytes) >= end);
        }
    }

    [Fact]
    public void AnOutputAndTheInputOfItsNameShareALocation()
    {
        var program = GlslTranslator.Translate([Vertex, Fragment], true);

        foreach (var name in new[] { "vUv", "vColor" })
        {
            var locations = program.Sources.Select(s => Regex.Match(s, $@"location = (\d+)\) (in|out) \w+ {name};").Groups[1].Value).ToArray();
            Assert.NotEmpty(locations[0]);
            Assert.Equal(locations[0], locations[1]);
        }
    }

    [Fact]
    public void AUniformTheStagesDisagreeOnIsRefused()
    {
        var other = Fragment.Replace("uniform vec3 uTint;", "uniform vec4 uTint;");
        Assert.Throws<System.NotSupportedException>(() => GlslTranslator.Translate([Vertex, other], true));
    }

    // One case per file, so a shader edit Vulkan rejects names itself
    public static TheoryData<string> ShaderFiles() => new(Directory.GetFiles("assets/shaders", "*.glsl").Select(f => Path.GetFileName(f)));

    [Theory]
    [MemberData(nameof(ShaderFiles))]
    public void EveryShaderOfTheGameCompilesForVulkan(string file)
    {
        var kind = file.Contains("vertex") ? ShaderKind.VertexShader
            : file.Contains("compute") ? ShaderKind.ComputeShader : ShaderKind.FragmentShader;
        var source = File.ReadAllText(Path.Combine("assets/shaders", file));
        var folder = Directory.CreateTempSubdirectory("voxel-spirv");
        try
        {
            using var compiler = new SpirvCompiler(folder.FullName);
            foreach (var defines in new[] { null, "#define CHUNK_DRAW", "#define FROM_DEPTH" })
            {
                var text = compiler.Preprocess(Shader.InjectDefines(source, defines), kind);
                var program = GlslTranslator.Translate([text], kind == ShaderKind.VertexShader);
                Assert.NotEmpty(compiler.Compile(program.Sources[0], kind));
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
