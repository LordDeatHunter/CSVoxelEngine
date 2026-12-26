using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan;
using Xunit;

namespace VoxelEngine.Tests.Graphics.Vulkan;

/// <summary>Which of several GPUs the Vulkan renderer takes.</summary>
public sealed class VulkanDeviceTests
{
    private static int Rank(PhysicalDeviceType type, DriverId driver = DriverId.MesaRadv) => VulkanDevice.Rank(type, driver);

    [Fact]
    public void ACardBeatsAnIntegratedGpuAndACpuDriverComesLast()
    {
        Assert.True(Rank(PhysicalDeviceType.DiscreteGpu) > Rank(PhysicalDeviceType.IntegratedGpu));
        foreach (var real in new[] { PhysicalDeviceType.IntegratedGpu, PhysicalDeviceType.VirtualGpu, PhysicalDeviceType.Other })
            Assert.True(Rank(real) > Rank(PhysicalDeviceType.Cpu));
    }

    [Fact]
    public void MoltenVkWinsOnlyBetweenDriversOfOneKindOfGpu()
    {
        Assert.True(Rank(PhysicalDeviceType.IntegratedGpu, DriverId.Moltenvk) > Rank(PhysicalDeviceType.IntegratedGpu));
        Assert.True(Rank(PhysicalDeviceType.DiscreteGpu) > Rank(PhysicalDeviceType.IntegratedGpu, DriverId.Moltenvk));
    }
}
