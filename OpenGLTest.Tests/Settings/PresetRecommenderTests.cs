using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Settings;

/// <summary>
/// The recommended preset (<see cref="PresetRecommender"/>): more of anything never lowers the pick, an integrated
/// GPU stays below what a big dedicated card gets, a software renderer gets the cheapest, unknown hardware the safe
/// middle, and the GPU kind is read from real renderer and vendor strings.
/// </summary>
public sealed class PresetRecommenderTests
{
    private static readonly int[] Vram = [512, 1024, 2048, 3072, 4096, 6144, 8192, 12288, 24576];
    private static readonly int[] Cores = [1, 2, 4, 6, 8, 12, 16, 32];
    private static readonly long[] Ram = [2048, 4096, 8192, 12288, 16384, 32768, 65536];

    private static HardwareInfo Dedicated(int vram, int cores, long ram) =>
        new("NVIDIA GeForce RTX 3060/PCIe/SSE2", "NVIDIA Corporation", vram, cores, ram);

    private static HardwareInfo Integrated(int cores, long ram) =>
        new("Intel(R) UHD Graphics 620", "Intel", null, cores, ram);

    private static IEnumerable<HardwareInfo> DedicatedMachines() =>
        from v in Vram from c in Cores from r in Ram select Dedicated(v, c, r);

    [Fact]
    public void AWeakerMachineNeverGetsAHigherPresetThanAStrongerOne()
    {
        var machines = DedicatedMachines().ToList();
        foreach (var weak in machines)
        foreach (var strong in machines)
        {
            if (weak.VramMb > strong.VramMb || weak.CpuCores > strong.CpuCores || weak.RamMb > strong.RamMb) continue;
            Assert.True(PresetRecommender.Recommend(weak) <= PresetRecommender.Recommend(strong), $"{weak} over {strong}");
        }

        foreach (var c in Cores)
        foreach (var r in Ram)
            Assert.True(PresetRecommender.Recommend(Integrated(c, r))
                        <= PresetRecommender.Recommend(Integrated(Cores.Max(), Ram.Max())));
    }

    [Fact]
    public void AnIntegratedGpuIsCappedBelowWhatABigDedicatedCardGets()
    {
        var bestIntegrated = Cores.SelectMany(c => Ram.Select(r => PresetRecommender.Recommend(Integrated(c, r)))).Max();
        var bestDedicated = DedicatedMachines().Select(PresetRecommender.Recommend).Max();
        Assert.True(bestIntegrated < bestDedicated);
        // The same machine is never worse off with the big card in it
        foreach (var c in Cores)
        foreach (var r in Ram)
            Assert.True(PresetRecommender.Recommend(Integrated(c, r)) <= PresetRecommender.Recommend(Dedicated(Vram.Max(), c, r)));
    }

    [Fact]
    public void ASoftwareRendererGetsTheCheapestPresetWhateverTheMachine()
    {
        foreach (var c in Cores)
        foreach (var r in Ram)
            Assert.Equal(GraphicsPresets.All[0],
                PresetRecommender.Recommend(new HardwareInfo("llvmpipe (LLVM 15.0.7, 256 bits)", "Mesa", 8192, c, r)));
    }

    [Fact]
    public void UnknownHardwareFallsBackToASafeMiddle()
    {
        var all = GraphicsPresets.All.ToArray();
        void AssertMiddle(HardwareInfo hardware)
        {
            var preset = PresetRecommender.Recommend(hardware);
            Assert.True(preset > all[0] && preset < all[^1], $"{hardware} got {preset}");
        }

        AssertMiddle(HardwareInfo.Unknown);
        // A dedicated card whose memory the driver does not report, on a strong machine
        AssertMiddle(Dedicated(0, Cores.Max(), Ram.Max()) with { VramMb = null });
        // A GPU no rule knows
        AssertMiddle(new HardwareInfo("Mystery Rasterizer 9000", "Acme", null, Cores.Max(), Ram.Max()));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3060/PCIe/SSE2", "NVIDIA Corporation", GpuKind.Dedicated)]
    [InlineData("Quadro T1000 with Max-Q Design/PCIe/SSE2", "NVIDIA Corporation", GpuKind.Dedicated)]
    [InlineData("NV134", "nouveau", GpuKind.Dedicated)]
    [InlineData("AMD Radeon RX 6700 XT", "ATI Technologies Inc.", GpuKind.Dedicated)]
    [InlineData("AMD Radeon RX 7900 XTX (radeonsi, navi31, LLVM 16.0.6)", "AMD", GpuKind.Dedicated)]
    [InlineData("AMD Radeon Pro 5500M", "ATI Technologies Inc.", GpuKind.Dedicated)]
    [InlineData("AMD Radeon(TM) Graphics", "ATI Technologies Inc.", GpuKind.Integrated)]
    [InlineData("AMD Radeon 780M Graphics", "ATI Technologies Inc.", GpuKind.Integrated)]
    [InlineData("AMD Radeon(TM) RX Vega 11 Graphics", "ATI Technologies Inc.", GpuKind.Integrated)]
    [InlineData("Intel(R) UHD Graphics 620", "Intel", GpuKind.Integrated)]
    [InlineData("Mesa Intel(R) Xe Graphics (TGL GT2)", "Intel", GpuKind.Integrated)]
    [InlineData("Intel(R) Arc(TM) Graphics", "Intel", GpuKind.Integrated)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Intel", GpuKind.Dedicated)]
    [InlineData("llvmpipe (LLVM 15.0.7, 256 bits)", "Mesa", GpuKind.Software)]
    [InlineData("Microsoft Basic Render Driver", "Microsoft Corporation", GpuKind.Software)]
    [InlineData("SVGA3D; build: RELEASE;  LLVM;", "VMware, Inc.", GpuKind.Software)]
    [InlineData("Mystery Rasterizer 9000", "Acme", GpuKind.Unknown)]
    public void TheGpuKindIsReadFromTheRendererAndVendor(string renderer, string vendor, GpuKind kind) =>
        Assert.Equal(kind, PresetRecommender.KindOf(new HardwareInfo(renderer, vendor, null, 8, 16384)));
}
