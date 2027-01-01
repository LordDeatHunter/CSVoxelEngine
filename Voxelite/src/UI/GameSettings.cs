using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player.Look;
using VoxelEngine.Settings;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI;

/// <summary>
/// Mutable player-facing settings with JSON persistence, shadowing the
/// <c>VoxelEngine.Config</c> constants they override. Every value is read live
/// (per frame or per draw), so changing one applies instantly with no rebuild; the config
/// constants stay the factory defaults <see cref="ResetToDefaults"/> restores. The graphics
/// options also read and write as one <see cref="GraphicsOptions"/> (<see cref="Graphics"/>), the
/// unit a <see cref="GraphicsPreset"/> sets; a first start with none saved takes the hardware's
/// recommended preset (<see cref="RecommendedGraphics"/>).
/// </summary>
public static class GameSettings
{
    // Display
    /// <summary>The renderer the next start uses; the one running is <see cref="RendererChoice.Running"/>.</summary>
    public static RendererKind Renderer { get; set; }
    public static bool VSync { get; set; }
    /// <summary>How the game sits on its monitor; applied by <c>MenuInput.SyncWindowSettings</c>.</summary>
    public static WindowMode WindowMode { get; set; }
    /// <summary>The size of a Windowed window, kept while another <see cref="WindowMode"/> is picked.</summary>
    public static int ResolutionIndex { get; set; }
    /// <summary>The GUI Scale row's pick: 0 = Auto, 1.. index <see cref="GuiScales"/> (1-based).</summary>
    public static int GuiScaleIndex { get; set; }
    public static int MaxFpsIndex { get; set; }
    /// <summary>Whether the HUD's top-left FPS counter shows (the [X] profiler overlay shows it regardless).</summary>
    public static bool ShowFps { get; set; } = true;

    // Graphics
    public static bool Shadows { get; set; }
    /// <summary>How the far shadow cascade is kept (<see cref="ShadowQualities"/>): Low none, Medium a laxer cached map,
    /// High the factory one.</summary>
    public static int ShadowQuality { get; set; }
    /// <summary>How canopy leaves look and whether grass hangs over its sides, a style of <see cref="LeafStyle"/>; applied by
    /// <c>MenuInput.SyncWindowSettings</c>, which remeshes what it changes.</summary>
    public static int Leaves { get; set; }
    /// <summary>How far a chunk still draws the leaves' fringe fins, a level of
    /// <see cref="VoxelEngine.Chunks.Meshing.FringeDistance"/>; the chunk passes read it every frame.</summary>
    public static int FringeDistance { get; set; }
    /// <summary>The light shafts through the canopy and clouds (<c>ScreenPasses.RenderGodrays</c>).</summary>
    public static bool Godrays { get; set; }
    /// <summary>The screen-space contact AO pass (<c>ScreenPasses.RenderContactAo</c>).</summary>
    public static bool ContactAo { get; set; }
    public static float LeafSway { get; set; }
    /// <summary>Whose bodies push plants aside, a level of <see cref="FloraPushLevels"/>; read every frame.</summary>
    public static int FloraPush { get; set; }
    public static float SunSize { get; set; }
    public static float SunGlow { get; set; }
    public static float Bloom { get; set; }
    public static float CloudOpacity { get; set; }

    // Water
    public static bool WaterReflections { get; set; }
    public static int ReflectionIndex { get; set; }
    public static float WaterWaves { get; set; }
    public static float WaterRefraction { get; set; }
    public static float WaterCaustics { get; set; }
    public static float WaterSunShafts { get; set; }

    /// <summary>The share of the window the world renders at (<see cref="RenderScales"/>): Auto, or a fixed level.</summary>
    public static int RenderScale { get; set; }

    /// <summary>How far the terrain past the real chunks draws (<see cref="FarDistances"/>).</summary>
    public static int FarDistance { get; set; }

    // Audio
    /// <summary>The ambience slider's position, 0..1; what plays scales by <see cref="AmbienceGain"/>.</summary>
    public static float AmbienceVolume { get; set; }
    /// <summary>The linear gain of the ambience slider, curved so its whole travel is heard.</summary>
    public static float AmbienceGain => MathF.Pow(AmbienceVolume, AudioConfig.AmbienceSliderExponent);
    public static float SfxVolume { get; set; }
    public static float MusicVolume { get; set; }
    /// <summary>3D audio: OpenAL Soft's HRTF, which places positional sounds in front, behind, above or below
    /// over headphones (plain left/right panning when off, better on speakers).</summary>
    public static bool Hrtf { get; set; }

    // Controls
    public static float MouseSensitivity { get; set; }
    public static float FieldOfView { get; set; }

    /// <summary>Whether the sprint key toggles instead of being held (see <see cref="SprintToggle"/>).</summary>
    public static bool SprintToggle { get; set; }

    // Gameplay
    /// <summary>Whether the [E] panel, the [P] quest book and the [M] map freeze the world like the pause menu does
    /// (singleplayer only).</summary>
    public static bool PauseInPanels { get; set; }

    /// <summary>Whether first person shows only the player's arms, not the torso and legs. Shadows, reflections, the F5
    /// view and other players keep the whole body.</summary>
    public static bool HideBodyInFirstPerson { get; set; }

    /// <summary>Whether the crafting page leaves out the recipes the player lacks materials for (its HIDE MISSING
    /// toggle).</summary>
    public static bool HideMissingRecipes { get; set; }

    /// <summary>Whether the [E] panel's inventory shows as a grid of icons with counts instead of a list of rows (the two
    /// buttons right of its search field).</summary>
    public static bool InventoryGrid { get; set; }

    /// <summary>The interface's look the player picked (the UI Look row), or null for the newest their player has reached.</summary>
    public static MaterialAge? UiLook { get; set; }

    // Not settings either: what the looks on offer and the main menu's go by, so a reset keeps them
    /// <summary>The best age any player of this machine has reached: the looks the UI Look row offers.</summary>
    public static MaterialAge ReachedAge { get; set; }

    /// <summary>The age of the player last played, whose look the main menu keeps; oak on the very first start.</summary>
    public static MaterialAge LastAge { get; set; }

    // Map
    /// <summary>Whether the top-right minimap is round instead of square (the [M] map screen's toggle).</summary>
    public static bool MinimapRound { get; set; }

    private static readonly HashSet<string> _hiddenCompassKinds = new(StringComparer.Ordinal);

    /// <summary>The kinds of icon the player took off the HUD compass (<see cref="VoxelEngine.Map.Markers.CompassKinds"/>, by key); they
    /// stay on the map.</summary>
    public static IReadOnlySet<string> HiddenCompassKinds => _hiddenCompassKinds;

    /// <summary>Takes a kind of icon off the HUD compass, or puts it back.</summary>
    public static void ToggleCompassKind(string kind)
    {
        if (!_hiddenCompassKinds.Remove(kind)) _hiddenCompassKinds.Add(kind);
    }

    /// <summary>Whether a clock shows its sun and moon disc instead of its hands (a crouched right-click with it switches).</summary>
    public static bool ClockShowsDisc { get; set; }

    // Identity (not a setting either: a reset keeps it)
    /// <summary>The name this player connects to servers and hosts under (<see cref="PlayerNames"/>), set on the multiplayer
    /// page; a fresh install picks a random one (<see cref="EnsurePlayerName"/>), so it is never empty once loaded.</summary>
    public static string PlayerName { get; set; } = PlayerNames.Fallback;

    /// <summary>Gives a missing or illegal <see cref="PlayerName"/> a fresh random one and saves it, so this install keeps
    /// the same name (and so its save files on every server) from then on.</summary>
    public static void EnsurePlayerName()
    {
        if (PlayerNames.IsValid(PlayerName) && _playerNameLoaded) return;
        PlayerName = PlayerNames.NewDefault(Random.Shared);
        _playerNameLoaded = true;
        Save();
    }

    /// <summary>What this player's character looks like, set on the main menu's character page.</summary>
    public static PlayerLook Look { get; set; } = PlayerLook.Default;

    // Whether the settings file held a legal name (a fresh install's default is replaced by a random one)
    private static bool _playerNameLoaded;

    // Hosting (the HOST page remembers the last choice, like a saved server; not a setting, so a reset keeps it)
    /// <summary>The port the last world was hosted on.</summary>
    public static int HostPort { get; set; } = ServerAddress.DefaultPort;

    /// <summary>Whether the last world was hosted with a UPnP port mapping.</summary>
    public static bool HostUpnp { get; set; }

    /// <summary>The graphics preset last picked (the selector, a first start or Reset to Recommended), null once
    /// Custom was saved. The selector shows it only while every option still equals it (<see cref="ShownPreset"/>).</summary>
    public static GraphicsPreset? PickedPreset { get; set; }

    /// <summary>What the preset selector shows: <see cref="PickedPreset"/>, or null (Custom) once any option differs from it.</summary>
    public static GraphicsPreset? ShownPreset => GraphicsPresets.Shown(PickedPreset, Graphics);

    /// <summary>Sets every graphics option to <paramref name="preset"/> and marks it picked (the caller saves).</summary>
    public static void ApplyPreset(GraphicsPreset preset)
    {
        Graphics = GraphicsPresets.Of(preset);
        PickedPreset = preset;
    }

    /// <summary>Every graphics option at once (the Graphics tab of the settings page). Setting it writes them all,
    /// clamped like a load; values outside a row's range never come from a preset.</summary>
    public static GraphicsOptions Graphics
    {
        get => new(Shadows, ShadowQuality, Leaves, FringeDistance, Godrays, ContactAo, LeafSway, FloraPush, SunSize, SunGlow, Bloom,
            CloudOpacity, WaterReflections, ReflectionIndex, WaterWaves, WaterRefraction, WaterCaustics, WaterSunShafts,
            RenderScale, FarDistance);
        set
        {
            Shadows = value.Shadows;
            ShadowQuality = Math.Clamp(value.ShadowQuality, ShadowQualities.Low, ShadowQualities.Ultra);
            Leaves = ClampLeaves(value.Leaves);
            FringeDistance = ClampFringeDistance(value.FringeDistance);
            Godrays = value.Godrays;
            ContactAo = value.ContactAo;
            LeafSway = value.LeafSway;
            FloraPush = ClampFloraPush(value.FloraPush);
            SunSize = value.SunSize;
            SunGlow = value.SunGlow;
            Bloom = value.Bloom;
            CloudOpacity = value.CloudOpacity;
            WaterReflections = value.WaterReflections;
            ReflectionIndex = Math.Clamp(value.ReflectionIndex, 0, ReflectionScales.Length - 1);
            WaterWaves = value.WaterWaves;
            WaterRefraction = value.WaterRefraction;
            WaterCaustics = value.WaterCaustics;
            WaterSunShafts = value.WaterSunShafts;
            RenderScale = Math.Clamp(value.RenderScale, RenderScales.Auto, RenderScales.Full);
            FarDistance = Math.Clamp(value.FarDistance, FarDistances.Shortest, FarDistances.Farthest);
        }
    }

    /// <summary>Window sizes offered by the resolution option row.</summary>
    public static readonly (int W, int H)[] Resolutions =
        [(1280, 720), (1600, 900), (1920, 1080), (2560, 1440)];

    /// <summary>Absolute multipliers of <see cref="UiCanvas.ReferenceSize"/> offered by the GUI Scale
    /// row, after its Auto entry.</summary>
    public static readonly float[] GuiScales = [0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f];

    /// <summary>The fixed GUI scale the player picked, or null for Auto (see
    /// <see cref="UiCanvas.EffectiveScale"/> for the fit cap).</summary>
    public static float? RequestedGuiScale =>
        GuiScaleIndex <= 0 ? null : GuiScales[Math.Clamp(GuiScaleIndex - 1, 0, GuiScales.Length - 1)];

    /// <summary>Frame-rate caps offered by the max-FPS option row; 0 means uncapped.</summary>
    public static readonly int[] MaxFpsOptions = [0, 30, 60, 120, 144, 240];

    /// <summary>Water reflection texture scales; the texture is this fraction of the viewport.</summary>
    public static readonly float[] ReflectionScales = [0.25f, 0.5f, 1f];

    private static int ClampLeaves(int style) => Math.Clamp(style, 0, LeafStyle.Names.Length - 1);

    private static int ClampFloraPush(int level) => Math.Clamp(level, 0, FloraPushLevels.Names.Length - 1);

    private static int ClampFringeDistance(int level) =>
        Math.Clamp(level, 0, VoxelEngine.Chunks.Meshing.FringeDistance.Names.Length - 1);

    public static void ResetToDefaults()
    {
        Renderer = RendererKind.OpenGl;
        VSync = false;
        WindowMode = WindowMode.Windowed;
        ResolutionIndex = 2;
        GuiScaleIndex = 0;
        MaxFpsIndex = 0;
        // The factory graphics are the High preset, every option at its config default
        ApplyPreset(GraphicsPreset.High);
        AmbienceVolume = AudioConfig.AmbienceVolume;
        SfxVolume = AudioConfig.SfxVolume;
        MusicVolume = AudioConfig.MusicVolume;
        Hrtf = AudioConfig.Hrtf;
        MouseSensitivity = 0.2f;
        FieldOfView = 70f;
        SprintToggle = false;
        PauseInPanels = false;
        HideBodyInFirstPerson = false;
        HideMissingRecipes = false;
        InventoryGrid = false;
        UiLook = null;
        MinimapRound = false;
        _hiddenCompassKinds.Clear();
        ClockShowsDisc = false;
        ShowFps = true;
    }

    /// <summary>Where the JSON lives (outside the repo, so it never dirties the checkout).</summary>
    public static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CSVoxelEngine", "settings.json");

    /// <summary>Loads the JSON file, clamping every value into range; missing or broken files
    /// keep the current values (defaults at startup). Returns whether the file held any graphics
    /// option: false on a first start (no file) or a file from before the graphics options, which
    /// is what lets the hardware's recommended preset be applied without overriding a player's choice.</summary>
    public static bool Load(string? path = null)
    {
        path ??= FilePath;
        SettingsDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
        if (dto == null) return false;

        // By name, so a renderer this build does not know leaves the default
        if (Enum.TryParse<RendererKind>(dto.Renderer, out var renderer) && Enum.IsDefined(renderer)) Renderer = renderer;
        if (dto.VSync is { } vSync) VSync = vSync;
        if (Enum.TryParse<WindowMode>(dto.WindowMode, out var windowMode) && Enum.IsDefined(windowMode)) WindowMode = windowMode;
        if (dto.ResolutionIndex is { } resolution) ResolutionIndex = Math.Clamp(resolution, 0, Resolutions.Length - 1);
        // Length, not Length - 1: index 0 is Auto and the fixed entries are 1..Length.
        if (dto.GuiScaleIndex is { } guiScale) GuiScaleIndex = Math.Clamp(guiScale, 0, GuiScales.Length);
        if (dto.MaxFpsIndex is { } maxFps) MaxFpsIndex = Math.Clamp(maxFps, 0, MaxFpsOptions.Length - 1);
        if (dto.Shadows is { } shadows) Shadows = shadows;
        if (dto.ShadowQuality is { } shadowQuality) ShadowQuality = Math.Clamp(shadowQuality, ShadowQualities.Low, ShadowQualities.Ultra);
        if (dto.Leaves is { } leaves) Leaves = ClampLeaves(leaves);
        else if (dto.FancyLeaves is { } fancyLeaves) Leaves = LeafStyle.FromFancy(fancyLeaves);
        if (dto.FringeDistance is { } fringeDistance) FringeDistance = ClampFringeDistance(fringeDistance);
        if (dto.Godrays is { } godrays) Godrays = godrays;
        if (dto.ContactAo is { } contactAo) ContactAo = contactAo;
        if (dto.LeafSway is { } leafSway) LeafSway = Math.Clamp(leafSway, 0f, SettingsRows.LeafSwayMax);
        if (dto.FloraPush is { } floraPush) FloraPush = ClampFloraPush(floraPush);
        if (dto.SunSize is { } sunSize) SunSize = Math.Clamp(sunSize, SettingsRows.SunSizeMin, SettingsRows.SunSizeMax);
        if (dto.SunGlow is { } sunGlow) SunGlow = Math.Clamp(sunGlow, 0f, SettingsRows.SunGlowMax);
        if (dto.Bloom is { } bloom) Bloom = Math.Clamp(bloom, 0f, SettingsRows.BloomMax);
        if (dto.CloudOpacity is { } clouds) CloudOpacity = Math.Clamp(clouds, 0f, 1f);
        if (dto.WaterReflections is { } reflections) WaterReflections = reflections;
        if (dto.ReflectionIndex is { } reflection) ReflectionIndex = Math.Clamp(reflection, 0, ReflectionScales.Length - 1);
        if (dto.WaterWaves is { } waves) WaterWaves = Math.Clamp(waves, 0f, SettingsRows.WaterWavesMax);
        if (dto.WaterRefraction is { } refraction) WaterRefraction = Math.Clamp(refraction, 0f, SettingsRows.WaterRefractionMax);
        if (dto.WaterCaustics is { } caustics) WaterCaustics = Math.Clamp(caustics, 0f, SettingsRows.WaterCausticsMax);
        if (dto.WaterSunShafts is { } shafts) WaterSunShafts = Math.Clamp(shafts, 0f, SettingsRows.WaterSunShaftsMax);
        if (dto.RenderScale is { } renderScale) RenderScale = Math.Clamp(renderScale, RenderScales.Auto, RenderScales.Full);
        if (dto.FarDistance is { } farDistance) FarDistance = Math.Clamp(farDistance, FarDistances.Shortest, FarDistances.Farthest);
        if (dto.AmbienceVolume is { } ambience) AmbienceVolume = Math.Clamp(ambience, 0f, 1f);
        if (dto.SfxVolume is { } sfx) SfxVolume = Math.Clamp(sfx, 0f, 1f);
        if (dto.MusicVolume is { } music) MusicVolume = Math.Clamp(music, 0f, 1f);
        if (dto.Hrtf is { } hrtf) Hrtf = hrtf;
        if (dto.MouseSensitivity is { } sensitivity) MouseSensitivity = Math.Clamp(sensitivity, SettingsRows.SensitivityMin, SettingsRows.SensitivityMax);
        if (dto.FieldOfView is { } fov) FieldOfView = Math.Clamp(fov, SettingsRows.FovMin, SettingsRows.FovMax);
        if (dto.SprintToggle is { } sprintToggle) SprintToggle = sprintToggle;
        if (dto.PauseInPanels is { } pauseInPanels) PauseInPanels = pauseInPanels;
        if (dto.HideBodyInFirstPerson is { } hideBody) HideBodyInFirstPerson = hideBody;
        if (dto.HideMissingRecipes is { } hideMissing) HideMissingRecipes = hideMissing;
        if (dto.InventoryGrid is { } inventoryGrid) InventoryGrid = inventoryGrid;
        // By name; one this build does not know is no pick
        if (dto.UiLook != null) UiLook = ParseAge(dto.UiLook);
        ReachedAge = ParseAge(dto.ReachedAge) ?? ReachedAge;
        LastAge = ParseAge(dto.LastAge) ?? LastAge;
        if (dto.MinimapRound is { } minimapRound) MinimapRound = minimapRound;
        if (dto.HiddenCompassKinds is { } hiddenKinds)
        {
            _hiddenCompassKinds.Clear();
            _hiddenCompassKinds.UnionWith(hiddenKinds.OfType<string>());
        }
        if (dto.ClockShowsDisc is { } clockShowsDisc) ClockShowsDisc = clockShowsDisc;
        if (dto.ShowFps is { } showFps) ShowFps = showFps;
        if (dto.HostPort is { } hostPort) HostPort = Math.Clamp(hostPort, ServerAddress.MinPort, ServerAddress.MaxPort);
        if (dto.HostUpnp is { } hostUpnp) HostUpnp = hostUpnp;
        // The picked preset, or for a file from before the selector the one its options match
        PickedPreset = Enum.TryParse<GraphicsPreset>(dto.GraphicsPreset, out var picked) ? picked
            : dto.GraphicsPreset == null ? GraphicsPresets.Matching(Graphics)
            : null;
        // A name is only saved while every option is the preset's, so it stands for the preset, not for the values it had
        // when the file was written: a preset retuned since then reaches the players who picked it
        if (dto.GraphicsPreset != null && PickedPreset is { } named)
            Graphics = GraphicsPresets.Of(named);
        // A file from before the fringe distance existed takes it from the preset it picked
        if (dto.FringeDistance == null && PickedPreset is { } pickedPreset)
            FringeDistance = GraphicsPresets.Of(pickedPreset).FringeDistance;
        if (PlayerNames.IsValid(dto.PlayerName))
        {
            PlayerName = dto.PlayerName!;
            _playerNameLoaded = true;
        }
        if (dto.Look is { } look) Look = PlayerLook.Load(look);
        return dto.HasGraphics;
    }

    public static void Save(string? path = null)
    {
        path ??= FilePath;
        var dto = new SettingsDto
        {
            Renderer = Renderer.ToString(),
            VSync = VSync,
            WindowMode = WindowMode.ToString(),
            ResolutionIndex = ResolutionIndex,
            GuiScaleIndex = GuiScaleIndex,
            MaxFpsIndex = MaxFpsIndex,
            Shadows = Shadows,
            ShadowQuality = ShadowQuality,
            GraphicsPreset = ShownPreset?.ToString() ?? CustomPreset,
            Leaves = Leaves,
            FringeDistance = FringeDistance,
            Godrays = Godrays,
            ContactAo = ContactAo,
            LeafSway = LeafSway,
            FloraPush = FloraPush,
            SunSize = SunSize,
            SunGlow = SunGlow,
            Bloom = Bloom,
            CloudOpacity = CloudOpacity,
            WaterReflections = WaterReflections,
            ReflectionIndex = ReflectionIndex,
            WaterWaves = WaterWaves,
            WaterRefraction = WaterRefraction,
            WaterCaustics = WaterCaustics,
            WaterSunShafts = WaterSunShafts,
            RenderScale = RenderScale,
            FarDistance = FarDistance,
            AmbienceVolume = AmbienceVolume,
            SfxVolume = SfxVolume,
            MusicVolume = MusicVolume,
            Hrtf = Hrtf,
            MouseSensitivity = MouseSensitivity,
            FieldOfView = FieldOfView,
            SprintToggle = SprintToggle,
            PauseInPanels = PauseInPanels,
            HideBodyInFirstPerson = HideBodyInFirstPerson,
            HideMissingRecipes = HideMissingRecipes,
            InventoryGrid = InventoryGrid,
            UiLook = UiLook?.ToString(),
            ReachedAge = ReachedAge.ToString(),
            LastAge = LastAge.ToString(),
            MinimapRound = MinimapRound,
            HiddenCompassKinds = [.. _hiddenCompassKinds],
            ClockShowsDisc = ClockShowsDisc,
            ShowFps = ShowFps,
            HostPort = HostPort,
            HostUpnp = HostUpnp,
            PlayerName = PlayerName,
            Look = Look.Save(),
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Warning: settings not saved ({e.Message})");
        }
    }

    private static MaterialAge? ParseAge(string? name) =>
        Enum.TryParse<MaterialAge>(name, out var age) && Enum.IsDefined(age) ? age : null;

    // What the file holds for a Custom selector (any name that is not a preset reads back as Custom)
    private const string CustomPreset = "Custom";

    // Nullable so a settings file written before a field existed keeps that field's default
    // instead of clobbering it with 0/false (a missing SfxVolume must not mean "muted").
    private sealed class SettingsDto
    {
        public string? Renderer { get; set; }
        public string? UiLook { get; set; }
        public string? ReachedAge { get; set; }
        public string? LastAge { get; set; }
        public bool? VSync { get; set; }
        public string? WindowMode { get; set; }
        public int? ResolutionIndex { get; set; }
        public int? GuiScaleIndex { get; set; }
        public int? MaxFpsIndex { get; set; }
        public bool? Shadows { get; set; }
        public int? ShadowQuality { get; set; }
        public string? GraphicsPreset { get; set; }
        public int? Leaves { get; set; }
        // Only read, from files older than the three-way Leaves option
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? FancyLeaves { get; set; }
        public int? FringeDistance { get; set; }
        public bool? Godrays { get; set; }
        public bool? ContactAo { get; set; }
        public float? LeafSway { get; set; }
        public int? FloraPush { get; set; }
        public float? SunSize { get; set; }
        public float? SunGlow { get; set; }
        public float? Bloom { get; set; }
        public float? CloudOpacity { get; set; }
        public bool? WaterReflections { get; set; }
        public int? ReflectionIndex { get; set; }
        public float? WaterWaves { get; set; }
        public float? WaterRefraction { get; set; }
        public float? WaterCaustics { get; set; }
        public float? WaterSunShafts { get; set; }
        public int? RenderScale { get; set; }
        public int? FarDistance { get; set; }
        public float? AmbienceVolume { get; set; }
        public float? SfxVolume { get; set; }
        public float? MusicVolume { get; set; }
        public bool? Hrtf { get; set; }
        public float? MouseSensitivity { get; set; }
        public float? FieldOfView { get; set; }
        public bool? SprintToggle { get; set; }
        public bool? PauseInPanels { get; set; }
        public bool? HideBodyInFirstPerson { get; set; }
        public bool? HideMissingRecipes { get; set; }
        public bool? InventoryGrid { get; set; }
        public bool? MinimapRound { get; set; }
        public string?[]? HiddenCompassKinds { get; set; }
        public bool? ClockShowsDisc { get; set; }
        public bool? ShowFps { get; set; }
        public int? HostPort { get; set; }
        public bool? HostUpnp { get; set; }
        public string? PlayerName { get; set; }
        public Dictionary<string, string>? Look { get; set; }

        // Whether any graphics option was in the file: every settings file written since the options
        // existed holds them all, so one is enough
        internal bool HasGraphics =>
            Shadows != null || ShadowQuality != null || Leaves != null || FancyLeaves != null || FringeDistance != null || Godrays != null || ContactAo != null || LeafSway != null || FloraPush != null
            || SunSize != null || SunGlow != null || Bloom != null || CloudOpacity != null || WaterReflections != null
            || ReflectionIndex != null || WaterWaves != null || WaterRefraction != null || WaterCaustics != null
            || WaterSunShafts != null || RenderScale != null || FarDistance != null;
    }
}
