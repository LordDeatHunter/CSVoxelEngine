using System;
using System.Text.RegularExpressions;

namespace VoxelEngine.Settings;

/// <summary>
/// Picks the recommended <see cref="GraphicsPreset"/> for a machine: a pure function of a <see cref="HardwareInfo"/>
/// (the reading lives in <c>VoxelEngine.Graphics.HardwareProbe</c>). The GPU sets a tier by its kind
/// (<see cref="KindOf"/>) and, for a dedicated card, its memory (<see cref="GraphicsConfig.DedicatedVramMb"/>); a
/// software renderer gets Low, an integrated GPU at most <see cref="GraphicsConfig.IntegratedMaxTier"/>, and a GPU
/// that cannot be classified, or a dedicated one whose memory is unreported, the safe middle
/// (<see cref="GraphicsConfig.UnknownGpuTier"/>). The CPU cores and the RAM then each cap that tier
/// (<see cref="GraphicsConfig.CpuCores"/>, <see cref="GraphicsConfig.RamMb"/>; an unknown count caps nothing), and
/// the weakest wins, so more of anything never lowers the pick.
/// </summary>
public static partial class PresetRecommender
{
    private const int TopTier = (int)GraphicsPreset.Ultra;

    /// <summary>The preset recommended for <paramref name="hardware"/>.</summary>
    public static GraphicsPreset Recommend(HardwareInfo hardware)
    {
        var gpu = KindOf(hardware) switch
        {
            GpuKind.Software => 0,
            GpuKind.Integrated => hardware.CpuCores >= GraphicsConfig.IntegratedTopCores
                                  && hardware.RamMb >= GraphicsConfig.IntegratedTopRamMb
                ? GraphicsConfig.IntegratedMaxTier
                : 0,
            GpuKind.Dedicated => hardware.VramMb is { } vram ? TierOf(vram, GraphicsConfig.DedicatedVramMb) : GraphicsConfig.UnknownGpuTier,
            _ => GraphicsConfig.UnknownGpuTier,
        };
        var cpu = hardware.CpuCores > 0 ? TierOf(hardware.CpuCores, GraphicsConfig.CpuCores) : TopTier;
        var ram = hardware.RamMb > 0 ? TierOf(hardware.RamMb, GraphicsConfig.RamMb) : TopTier;
        return (GraphicsPreset)Math.Min(gpu, Math.Min(cpu, ram));
    }

    /// <summary>
    /// The kind of GPU the GL renderer and vendor strings name. Software and virtual renderers first; then NVIDIA
    /// (always discrete); AMD, whose APUs say "Radeon Graphics", "Radeon 780M" or "RX Vega 8" while its cards say RX,
    /// Pro, R9 or HD; and Intel, whose only discrete line is Arc A/B (a bare "Arc Graphics" is the integrated one).
    /// </summary>
    public static GpuKind KindOf(HardwareInfo hardware)
    {
        var renderer = hardware.Renderer.ToUpperInvariant();
        var vendor = hardware.Vendor.ToUpperInvariant();
        if (SoftwareRenderer().IsMatch(renderer)) return GpuKind.Software;
        if (vendor.Contains("NVIDIA") || vendor.Contains("NOUVEAU") || NvidiaRenderer().IsMatch(renderer))
            return GpuKind.Dedicated;
        if (renderer.Contains("RADEON") || vendor.Contains("AMD") || vendor.Contains("ATI TECHNOLOGIES"))
        {
            if (AmdIntegrated().IsMatch(renderer)) return GpuKind.Integrated;
            return AmdDedicated().IsMatch(renderer) ? GpuKind.Dedicated : GpuKind.Unknown;
        }
        if (vendor.Contains("INTEL") || renderer.Contains("INTEL"))
            return IntelArcCard().IsMatch(renderer) ? GpuKind.Dedicated : GpuKind.Integrated;
        return GpuKind.Unknown;
    }

    // How many of the ascending thresholds the value reaches: 0 = Low ... thresholds.Length = Ultra
    private static int TierOf(long value, ReadOnlySpan<int> thresholds)
    {
        var tier = 0;
        foreach (var threshold in thresholds)
            if (value >= threshold) tier++;
        return tier;
    }

    [GeneratedRegex(@"LLVMPIPE|SOFTPIPE|SWIFTSHADER|BASIC RENDER|GDI GENERIC|SVGA3D|VIRGL|SOFTWARE RASTERIZER")]
    private static partial Regex SoftwareRenderer();

    [GeneratedRegex(@"GEFORCE|QUADRO|NVIDIA|\bRTX\b")]
    private static partial Regex NvidiaRenderer();

    [GeneratedRegex(@"RADEON(\(TM\))? GRAPHICS|RADEON(\(TM\))? \d{3}M\b|VEGA ?(3|6|8|10|11)\b")]
    private static partial Regex AmdIntegrated();

    [GeneratedRegex(@"\bRX\b|\bPRO\b|FIREPRO|\bR[579] |\bHD \d")]
    private static partial Regex AmdDedicated();

    [GeneratedRegex(@"ARC(\(TM\))? [AB]\d")]
    private static partial Regex IntelArcCard();
}
