using VoxelEngine.Settings;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The popup over the settings page after the renderer was changed: whether to restart now, or, for a machine that cannot
/// run Vulkan, why the change was refused. <paramref name="CanRestart"/> is false for the second, which only has OK.
/// </summary>
public sealed record RestartPrompt(string Title, string Message, bool CanRestart)
{
    public const string RestartLabel = "RESTART";
    public const string LaterLabel = "LATER";
    public const string OkLabel = "OK";

    /// <summary>The question for a new pick, null when it is the renderer already running: nothing to restart for.</summary>
    public static RestartPrompt? For(RendererKind picked, RendererKind running, bool inWorld)
    {
        if (picked == running) return null;
        return new RestartPrompt($"Switch to {RendererChoice.Names[(int)picked]}?",
            inWorld ? "This needs a restart. Your world is saved first."
                : "This needs a restart. LATER switches at the next start.", true);
    }

    /// <summary>Why Vulkan stays off.</summary>
    public static RestartPrompt Unavailable(string reason) => new("Vulkan is not available", $"Staying on OpenGL: {reason}.", false);
}
