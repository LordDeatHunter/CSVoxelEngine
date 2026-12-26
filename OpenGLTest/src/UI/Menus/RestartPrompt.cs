using VoxelEngine.Settings;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The popup over the settings page after the renderer was changed: whether to restart now, or, for a machine that cannot
/// run the picked one, why the change was refused. <paramref name="CanRestart"/> is false for the second, which only has OK.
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

    /// <summary>Why <paramref name="picked"/> stays off.</summary>
    public static RestartPrompt Unavailable(RendererKind picked, string reason)
    {
        var stays = picked == RendererKind.Vulkan ? RendererKind.OpenGl : RendererKind.Vulkan;
        return new RestartPrompt($"{RendererChoice.Names[(int)picked]} can't run", $"Staying on {RendererChoice.Names[(int)stays]}: {reason}.", false);
    }
}
