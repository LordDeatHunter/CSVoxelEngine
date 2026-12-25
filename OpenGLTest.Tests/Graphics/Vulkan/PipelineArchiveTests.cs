using System.IO;
using System.Linq;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;
using Xunit;

namespace VoxelEngine.Tests.Graphics.Vulkan;

/// <summary>What the Vulkan renderer remembers between runs to build its pipelines ahead of the first draw.</summary>
public sealed class PipelineArchiveTests
{
    private static GlProgram Program(int id, string hash) =>
        new(id, GlslTranslator.Translate(["#version 460 core\nlayout (location = 0) in vec3 aPos;\nvoid main() { gl_Position = vec4(aPos, 1.0); }\n"], true))
        {
            Hash = hash,
        };

    private static PipelineKey KeyFor(GlProgram program, VertexLayout layout, uint blend) =>
        new(program.Id, layout.Id, blend, PipelineStates.AllColors, 0, Format.R8G8B8A8Unorm, Format.Undefined, Format.D32Sfloat, 0);

    [Fact]
    public void APipelineComesBackForItsProgramAndGoesWithIt()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var layouts = new VertexLayouts();
            var first = new PipelineArchive(path);
            var (kept, edited) = (Program(1, "kept"), Program(2, "edited"));
            foreach (var program in new[] { kept, edited })
            {
                Assert.Empty(first.For(program, layouts));
                var layout = layouts.Constant(program);
                first.Add(program, KeyFor(program, layout, 9), layout);
            }
            first.Save();

            // The next run numbers its programs and layouts anew, and one shader was changed since
            var second = new PipelineArchive(path);
            layouts = new VertexLayouts();
            var renumbered = Program(5, "kept");
            var (key, found) = Assert.Single(second.For(renumbered, layouts));
            Assert.Equal(KeyFor(renumbered, found, 9), key);
            Assert.Same(layouts.Constant(renumbered), found);
            Assert.Empty(second.For(Program(6, "new source"), layouts));
            second.Save();

            // Not drawn with this time, but its program is still there; the changed one's is not
            var third = new PipelineArchive(path);
            Assert.Single(third.For(renumbered, layouts).ToArray());
            Assert.Empty(third.For(edited, layouts));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
