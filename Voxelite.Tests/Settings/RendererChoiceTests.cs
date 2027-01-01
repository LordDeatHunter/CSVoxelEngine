using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Settings;

/// <summary>Which renderer a start picks.</summary>
public sealed class RendererChoiceTests
{
    [Fact]
    public void AMachineWithoutVulkanStartsOnOpenGl() =>
        Assert.Equal(RendererKind.OpenGl, RendererChoice.Start(RendererKind.Vulkan, null, () => "no driver"));
}
