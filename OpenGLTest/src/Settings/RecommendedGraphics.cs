using VoxelEngine.UI;

namespace VoxelEngine.Settings;

/// <summary>
/// The hardware's recommended graphics preset: the machine detected at startup (<see cref="Hardware"/>), its
/// classification (<see cref="PresetRecommender"/>), the first-start pick (<see cref="Startup"/>) and the
/// settings page's Reset to Recommended (<see cref="Apply"/>). Main thread.
/// </summary>
public static class RecommendedGraphics
{
    /// <summary>The machine read at startup; <see cref="HardwareInfo.Unknown"/> until then (and in a run without GL).</summary>
    public static HardwareInfo Hardware { get; private set; } = HardwareInfo.Unknown;

    /// <summary>The preset <see cref="Hardware"/> is given.</summary>
    public static GraphicsPreset Preset => PresetRecommender.Recommend(Hardware);

    /// <summary>
    /// Records the detected <paramref name="hardware"/> and logs it with its recommended preset. On a first start
    /// (<paramref name="graphicsSaved"/> false: no settings file, or one without any graphics option) the preset is
    /// applied and saved (to <paramref name="path"/>, the settings file when null); otherwise the saved graphics stay.
    /// </summary>
    public static void Startup(HardwareInfo hardware, bool graphicsSaved, string? path = null)
    {
        Hardware = hardware;
        Log.WriteLine($"Hardware: {hardware} -> recommended graphics preset {Preset}");
        if (graphicsSaved)
        {
            Log.WriteLine($"Graphics: keeping the saved settings ({GameSettings.ShownPreset?.ToString() ?? "Custom"})");
            return;
        }
        Apply();
        GameSettings.Save(path);
        Log.WriteLine($"Graphics: first start, applied the recommended {Preset} preset");
    }

    /// <summary>Applies the recommended preset to every graphics option and picks it (the caller saves).</summary>
    public static void Apply() => GameSettings.ApplyPreset(Preset);
}
