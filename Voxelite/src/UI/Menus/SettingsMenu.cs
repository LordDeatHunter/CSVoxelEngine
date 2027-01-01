using System;
using System.Linq;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Items;
using VoxelEngine.Settings;

namespace VoxelEngine.UI.Menus;

/// <summary>What a click on the settings page landed on; Row indexes <see cref="SettingsRows.All"/> (or, for a Tab,
/// <see cref="SettingsRows.Tabs"/>). Fraction is how far along a slider's track, or an options row's control, the
/// click fell (0..1).</summary>
public enum SettingsHitKind
{
    None,
    Back,
    Tab,
    Toggle,
    Slider,
    Options,
    Button,
    Restart,
    DismissPrompt,
}

public readonly record struct SettingsHit(SettingsHitKind Kind, int Row = -1, float Fraction = 0f);

public abstract record SettingsRow(string Section, string Label);
public sealed record ToggleRow(string Section, string Label, Func<bool> Get, Action<bool> Set)
    : SettingsRow(Section, Label);
public sealed record SliderRow(string Section, string Label, float Min, float Max, int Decimals,
    string Suffix, Func<float> Get, Action<float> Set) : SettingsRow(Section, Label);
/// <summary>An options row. <paramref name="Unmatched"/>, when set, is what it shows while <c>Get</c> returns -1 (the
/// preset row's Custom: the options match no entry); stepping from there goes to the first or the last entry.
/// <paramref name="Disabled"/>, when set, says in a word or two why the row does nothing now, or null while it works.
/// <paramref name="Offered"/>, when set, is how many of the options, from the first, can be picked now.</summary>
public sealed record OptionsRow(string Section, string Label, string[] Options,
    Func<int> Get, Action<int> Set, string? Unmatched = null, Func<string?>? Disabled = null,
    Func<int>? Offered = null) : SettingsRow(Section, Label);
/// <summary>A row whose control is one button (<paramref name="Text"/>) that runs <paramref name="Press"/>; its value
/// column shows <paramref name="Value"/>.</summary>
public sealed record ButtonRow(string Section, string Label, string Text, Func<string> Value, Action Press)
    : SettingsRow(Section, Label);

/// <summary>One tab of the settings page: its name on the tab strip and its sections in two columns, each a card of
/// its rows under its name, top to bottom.</summary>
public sealed record SettingsTab(string Name, string[][] Columns);

/// <summary>
/// The settings page's tabs and rows: section, label, widget kind and the getter/setter into
/// <see cref="GameSettings"/>. Setters only mutate + save (via <see cref="VoxelEngine.App.MenuInput"/>); the
/// engine reads the values live, and window-level ones (and the leaf style) are synced per frame, so no
/// row needs its own apply hook. The GUI Scale row is read by <c>UiPasses.RenderUI</c> every
/// frame through <see cref="GameSettings.RequestedGuiScale"/>. Every graphics option lives on the
/// Graphics tab with the preset selector (<see cref="PresetRow"/>) and Reset to Recommended.
/// </summary>
public static class SettingsRows
{
    public const float LeafSwayMax = 2f;
    public const float SunSizeMin = 0.5f;
    public const float SunSizeMax = 8f;
    public const float SunGlowMax = 1.5f;
    public const float BloomMax = 2f;
    public const float WaterWavesMax = 4f;
    public const float WaterRefractionMax = 0.15f;
    public const float WaterCausticsMax = 1.5f;
    public const float WaterSunShaftsMax = 0.3f;
    public const float SensitivityMin = 0.05f;
    public const float SensitivityMax = 0.6f;
    public const float FovMin = 60f;
    public const float FovMax = 100f;

    /// <summary>The page's tabs, left to right on the tab strip; every section sits on exactly one.</summary>
    public static readonly SettingsTab[] Tabs =
    [
        new("General", [["Display", "Gameplay"], ["Audio", "Controls"]]),
        new("Graphics", [["Quality", "Graphics"], ["Water"]]),
    ];

    /// <summary>Every section of every tab.</summary>
    public static readonly string[] Sections = Tabs.SelectMany(t => t.Columns.SelectMany(c => c)).ToArray();

    /// <summary>The tab a section sits on, an index into <see cref="Tabs"/>.</summary>
    public static int TabOf(string section) =>
        Array.FindIndex(Tabs, t => t.Columns.Any(c => Array.IndexOf(c, section) >= 0));

    /// <summary>The preset selector: the picked preset while every graphics option still equals it, Custom once any
    /// one differs (<see cref="GameSettings.ShownPreset"/>); picking one applies all of its options.</summary>
    public static readonly OptionsRow PresetRow = new("Quality", "Preset",
        [.. GraphicsPresets.All.ToArray().Select(p => p.ToString())],
        () => GameSettings.ShownPreset is { } preset ? (int)preset : -1,
        v => GameSettings.ApplyPreset((GraphicsPreset)v), "Custom");

    /// <summary>The GUI Scale row's labels: Auto, then every <see cref="GameSettings.GuiScales"/> entry
    /// through <see cref="UiCanvas.FormatScale"/>, so the length is always 1 + GuiScales.Length.</summary>
    public static readonly string[] GuiScaleOptions = ["Auto", .. GameSettings.GuiScales.Select(UiCanvas.FormatScale)];

    /// <summary>A single static instance: the settings page recognizes it by reference to show the
    /// effective scale while the pick is capped.</summary>
    public static readonly OptionsRow GuiScaleRow = new("Display", "GUI Scale", GuiScaleOptions,
        () => GameSettings.GuiScaleIndex, v => GameSettings.GuiScaleIndex = v);

    /// <summary>The renderer of the next start; a pick that is not the running one asks for a restart
    /// (<see cref="RestartPrompt"/>).</summary>
    public static readonly OptionsRow RendererRow = new("Display", "Renderer", RendererChoice.Names,
        () => (int)GameSettings.Renderer, v => GameSettings.Renderer = (RendererKind)v);

    /// <summary>The size of a Windowed window. The other modes take the desktop's, which the page shows in its place
    /// (it recognizes the row by reference).</summary>
    public static readonly OptionsRow ResolutionRow = new("Display", "Resolution",
        [.. GameSettings.Resolutions.Select(r => $"{r.W}x{r.H}")],
        () => GameSettings.ResolutionIndex, v => GameSettings.ResolutionIndex = v,
        Disabled: () => GameSettings.WindowMode == WindowMode.Windowed ? null : "Windowed only");

    /// <summary>What the interface is made of: the newest look the player has reached, or one reached before. Looks nobody on
    /// this machine has reached are not offered.</summary>
    public static readonly OptionsRow UiLookRow = new("Display", "UI Look",
        ["Newest reached", .. Enum.GetValues<MaterialAge>().Select(age => Look.UiLook.Of(age).Name)],
        () => GameSettings.UiLook is { } age ? (int)age + 1 : 0,
        v => GameSettings.UiLook = v == 0 ? null : (MaterialAge)(v - 1),
        Offered: () => (int)GameSettings.ReachedAge + 2);

    public static readonly SettingsRow[] All =
    [
        RendererRow,
        new ToggleRow("Display", "VSync",
            () => GameSettings.VSync, v => GameSettings.VSync = v),
        new OptionsRow("Display", "Window Mode", Enum.GetNames<WindowMode>(),
            () => (int)GameSettings.WindowMode, v => GameSettings.WindowMode = (WindowMode)v),
        ResolutionRow,
        GuiScaleRow,
        UiLookRow,
        new OptionsRow("Display", "Max FPS",
            ["Unlimited", "30", "60", "120", "144", "240"],
            () => GameSettings.MaxFpsIndex, v => GameSettings.MaxFpsIndex = v),
        new ToggleRow("Display", "Show FPS",
            () => GameSettings.ShowFps, v => GameSettings.ShowFps = v),

        PresetRow,
        new ButtonRow("Quality", "Recommended", "RESET", () => RecommendedGraphics.Preset.ToString(),
            RecommendedGraphics.Apply),
        new OptionsRow("Quality", "Render Scale", RenderScales.Names,
            () => GameSettings.RenderScale, v => GameSettings.RenderScale = v),

        new OptionsRow("Graphics", "Far Distance", FarDistances.Names,
            () => GameSettings.FarDistance, v => GameSettings.FarDistance = v),
        new ToggleRow("Graphics", "Shadows",
            () => GameSettings.Shadows, v => GameSettings.Shadows = v),
        new OptionsRow("Graphics", "Shadow Quality", ShadowQualities.Names,
            () => GameSettings.ShadowQuality, v => GameSettings.ShadowQuality = v),
        new OptionsRow("Graphics", "Leaves", LeafStyle.Names,
            () => GameSettings.Leaves, v => GameSettings.Leaves = v),
        new OptionsRow("Graphics", "Leaf Fringe Distance", FringeDistance.Names,
            () => GameSettings.FringeDistance, v => GameSettings.FringeDistance = v),
        new ToggleRow("Graphics", "Godrays",
            () => GameSettings.Godrays, v => GameSettings.Godrays = v),
        new ToggleRow("Graphics", "Screen-Space AO",
            () => GameSettings.ContactAo, v => GameSettings.ContactAo = v),
        new SliderRow("Graphics", "Leaf Sway", 0f, LeafSwayMax, 2, "",
            () => GameSettings.LeafSway, v => GameSettings.LeafSway = v),
        new OptionsRow("Graphics", "Plants Move Away", FloraPushLevels.Names,
            () => GameSettings.FloraPush, v => GameSettings.FloraPush = v),
        new SliderRow("Graphics", "Sun Size", SunSizeMin, SunSizeMax, 1, "deg",
            () => GameSettings.SunSize, v => GameSettings.SunSize = v),
        new SliderRow("Graphics", "Sun Glow", 0f, SunGlowMax, 2, "",
            () => GameSettings.SunGlow, v => GameSettings.SunGlow = v),
        new SliderRow("Graphics", "Bloom", 0f, BloomMax, 2, "",
            () => GameSettings.Bloom, v => GameSettings.Bloom = v),
        new SliderRow("Graphics", "Clouds", 0f, 1f, 2, "",
            () => GameSettings.CloudOpacity, v => GameSettings.CloudOpacity = v),

        new ToggleRow("Water", "Reflections",
            () => GameSettings.WaterReflections, v => GameSettings.WaterReflections = v),
        new OptionsRow("Water", "Reflection Quality",
            ["Low", "Medium", "High"],
            () => GameSettings.ReflectionIndex, v => GameSettings.ReflectionIndex = v),
        new SliderRow("Water", "Waves", 0f, WaterWavesMax, 2, "",
            () => GameSettings.WaterWaves, v => GameSettings.WaterWaves = v),
        new SliderRow("Water", "Refraction", 0f, WaterRefractionMax, 3, "",
            () => GameSettings.WaterRefraction, v => GameSettings.WaterRefraction = v),
        new SliderRow("Water", "Caustics", 0f, WaterCausticsMax, 2, "",
            () => GameSettings.WaterCaustics, v => GameSettings.WaterCaustics = v),
        new SliderRow("Water", "Sun Shafts", 0f, WaterSunShaftsMax, 3, "",
            () => GameSettings.WaterSunShafts, v => GameSettings.WaterSunShafts = v),

        new SliderRow("Audio", "Ambience", 0f, 1f, 2, "",
            () => GameSettings.AmbienceVolume, v => GameSettings.AmbienceVolume = v),
        new SliderRow("Audio", "SFX", 0f, 1f, 2, "",
            () => GameSettings.SfxVolume, v => GameSettings.SfxVolume = v),
        new SliderRow("Audio", "Music", 0f, 1f, 2, "",
            () => GameSettings.MusicVolume, v => GameSettings.MusicVolume = v),
        new ToggleRow("Audio", "3D Audio (Headphones)",
            () => GameSettings.Hrtf, v => GameSettings.Hrtf = v),

        new SliderRow("Controls", "Mouse Sensitivity", SensitivityMin, SensitivityMax, 2, "",
            () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v),
        new ToggleRow("Controls", "Sprint Toggle",
            () => GameSettings.SprintToggle, v => GameSettings.SprintToggle = v),
        new SliderRow("Controls", "Field of View", FovMin, FovMax, 0, "deg",
            () => GameSettings.FieldOfView, v => GameSettings.FieldOfView = v),

        new ToggleRow("Gameplay", "Pause in Inventory, Quests, Map",
            () => GameSettings.PauseInPanels, v => GameSettings.PauseInPanels = v),
        new ToggleRow("Gameplay", "Hide Body in First Person",
            () => GameSettings.HideBodyInFirstPerson, v => GameSettings.HideBodyInFirstPerson = v),
    ];

    /// <summary>Indexes into <see cref="All"/> of the rows in one section, in draw order.</summary>
    public static int[] RowsInSection(string section)
    {
        var rows = new int[All.Length];
        var n = 0;
        for (var i = 0; i < All.Length; i++)
            if (All[i].Section == section)
                rows[n++] = i;
        Array.Resize(ref rows, n);
        return rows;
    }

    public static string FormatValue(SettingsRow row) => row switch
    {
        ToggleRow t => t.Get() ? "ON" : "OFF",
        SliderRow s => s.Get().ToString($"F{s.Decimals}") + (s.Suffix.Length > 0 ? $" {s.Suffix}" : ""),
        OptionsRow { Unmatched: { } unmatched } o when o.Get() < 0 => unmatched,
        OptionsRow o => o.Options[Math.Clamp(o.Get(), 0, o.Options.Length - 1)],
        ButtonRow b => b.Value(),
        _ => "",
    };

    /// <summary>Steps an options row by <paramref name="step"/> (-1 or +1), wrapping; from its unmatched value (-1)
    /// forward goes to the first entry and back to the last.</summary>
    public static void Step(OptionsRow row, int step)
    {
        var count = row.Offered?.Invoke() ?? row.Options.Length;
        var current = row.Get();
        if (current < 0) current = step > 0 ? -1 : count;
        row.Set(((current + step) % count + count) % count);
    }
}

