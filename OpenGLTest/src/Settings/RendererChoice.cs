using System;

namespace VoxelEngine.Settings;

/// <summary>
/// Which renderer this process runs. The window is made for one API, so the choice is taken once at startup
/// (<see cref="Start"/>) from the saved setting, or from <see cref="Variable"/> for a benchmark or a scenario; changing the
/// setting only matters to the next start.
/// </summary>
public static class RendererChoice
{
    /// <summary>Dev override: <c>vulkan</c> or <c>opengl</c> for this run only, whatever the setting says.</summary>
    public const string Variable = "VOXEL_RENDERER";

    /// <summary>The settings row's labels, by <see cref="RendererKind"/>.</summary>
    public static readonly string[] Names = ["OpenGL", "Vulkan"];

    /// <summary>The renderer of a fresh install. macOS stops at OpenGL 4.1, so a Mac starts on Vulkan.</summary>
    public static RendererKind Default => OperatingSystem.IsMacOS() ? RendererKind.Vulkan : RendererKind.OpenGl;

    /// <summary>The renderer this process runs.</summary>
    public static RendererKind Running { get; private set; }

    /// <summary>Decides <see cref="Running"/>; <paramref name="unsupported"/> says why Vulkan cannot run here, null when it can,
    /// and is asked only when Vulkan is wanted.</summary>
    internal static RendererKind Start(RendererKind saved, string? overridden, Func<string?> unsupported)
    {
        var wanted = Parse(overridden) ?? saved;
        if (wanted == RendererKind.Vulkan && unsupported() is { } reason)
        {
            Log.Warn($"Vulkan cannot run here ({reason}); using OpenGL");
            wanted = RendererKind.OpenGl;
        }
        return Running = wanted;
    }

    private static RendererKind? Parse(string? name) =>
        Enum.TryParse<RendererKind>(name?.Trim(), ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : null;
}
