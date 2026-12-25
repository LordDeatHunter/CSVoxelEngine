using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Settings;

/// <summary>Which renderer a start picks.</summary>
public sealed class RendererChoiceTests
{
    [Theory]
    [InlineData(RendererKind.OpenGl, null, RendererKind.OpenGl)]
    [InlineData(RendererKind.Vulkan, null, RendererKind.Vulkan)]
    [InlineData(RendererKind.OpenGl, "vulkan", RendererKind.Vulkan)]
    [InlineData(RendererKind.Vulkan, "OpenGL", RendererKind.OpenGl)]
    [InlineData(RendererKind.Vulkan, "directx", RendererKind.Vulkan)]
    [InlineData(RendererKind.OpenGl, "7", RendererKind.OpenGl)]
    public void TheOverrideWinsAndNonsenseLeavesTheSetting(RendererKind saved, string? overridden, RendererKind expected) =>
        Assert.Equal(expected, RendererChoice.Start(saved, overridden, () => null));

    [Fact]
    public void AMachineWithoutVulkanStartsOnOpenGl() =>
        Assert.Equal(RendererKind.OpenGl, RendererChoice.Start(RendererKind.Vulkan, null, () => "no driver"));

    [Fact]
    public void VulkanIsOnlyProbedWhenItIsWanted()
    {
        var probed = false;
        RendererChoice.Start(RendererKind.OpenGl, null, () =>
        {
            probed = true;
            return null;
        });
        Assert.False(probed);
    }
}
