using System;
using System.Collections.Generic;
using System.Globalization;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Settings;

/// <summary>
/// The <c>VOXEL_GRAPHICS</c> dev override: a comma-separated list read once at startup that sets graphics options
/// for one run without touching the settings file, so a perf-lab capture can price one feature by switching it off.
/// A token is a preset name (<c>low</c>, <c>medium</c>, <c>high</c>, <c>ultra</c>, or <c>recommended</c> for the
/// hardware's) or <c>option=value</c>, the option a <see cref="GraphicsOptions"/> member name (case ignored) and the
/// value a number or, for a switch, <c>on</c>/<c>off</c>/<c>1</c>/<c>0</c>/<c>true</c>/<c>false</c>; <c>leaves</c> takes a
/// style name (<c>fast</c>, <c>balanced</c>, <c>fancy</c>) and <c>fancyleaves=on|off</c> still picks fancy or fast. Tokens apply in
/// order, so <c>high,shadows=off</c> is High without the shadow pass. GL-free.
/// </summary>
public static class GraphicsOverride
{
    /// <summary>The environment variable the override is read from.</summary>
    public const string Variable = "VOXEL_GRAPHICS";

    /// <summary>Applies <paramref name="spec"/> to <paramref name="options"/>, <c>recommended</c> standing for
    /// <paramref name="recommended"/>. A token that names no preset or option, or whose value does not parse, is
    /// skipped and added to <paramref name="rejected"/>.</summary>
    public static GraphicsOptions Apply(GraphicsOptions options, string spec, GraphicsPreset recommended, List<string> rejected)
    {
        foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = raw.IndexOf('=');
            if (equals < 0)
            {
                if (raw.Equals("recommended", StringComparison.OrdinalIgnoreCase))
                    options = GraphicsPresets.Of(recommended);
                else if (Enum.TryParse<GraphicsPreset>(raw, ignoreCase: true, out var preset) && Enum.IsDefined(preset))
                    options = GraphicsPresets.Of(preset);
                else
                    rejected.Add(raw);
                continue;
            }

            var applied = With(options, raw[..equals].Trim(), raw[(equals + 1)..].Trim());
            if (applied is { } next)
                options = next;
            else
                rejected.Add(raw);
        }
        return options;
    }

    // options with one member set from text, or null when the name or the value is not understood
    private static GraphicsOptions? With(GraphicsOptions o, string name, string value)
    {
        var on = ParseSwitch(value);
        var number = float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && float.IsFinite(f)
            ? f
            : (float?)null;
        return name.ToLowerInvariant() switch
        {
            "shadows" when on is { } b => o with { Shadows = b },
            "shadowquality" when number is { } n && n == MathF.Floor(n) => o with { ShadowQuality = (int)n },
            "leaves" when LeafStyle.TryParse(value, out var style) => o with { Leaves = style },
            "fancyleaves" when on is { } b => o with { Leaves = LeafStyle.FromFancy(b) },
            "fringedistance" when number is { } n && n == MathF.Floor(n) => o with { FringeDistance = (int)n },
            "godrays" when on is { } b => o with { Godrays = b },
            "contactao" when on is { } b => o with { ContactAo = b },
            "waterreflections" when on is { } b => o with { WaterReflections = b },
            "reflectionindex" when number is { } n && n == MathF.Floor(n) => o with { ReflectionIndex = (int)n },
            "leafsway" when number is { } n => o with { LeafSway = n },
            "florapush" when number is { } n && n == MathF.Floor(n) => o with { FloraPush = (int)n },
            "sunsize" when number is { } n => o with { SunSize = n },
            "sunglow" when number is { } n => o with { SunGlow = n },
            "bloom" when number is { } n => o with { Bloom = n },
            "cloudopacity" when number is { } n => o with { CloudOpacity = n },
            "waterwaves" when number is { } n => o with { WaterWaves = n },
            "waterrefraction" when number is { } n => o with { WaterRefraction = n },
            "watercaustics" when number is { } n => o with { WaterCaustics = n },
            "watersunshafts" when number is { } n => o with { WaterSunShafts = n },
            "renderscale" when number is { } n && n == MathF.Floor(n) => o with { RenderScale = (int)n },
            "fardistance" when number is { } n && n == MathF.Floor(n) => o with { FarDistance = (int)n },
            _ => null,
        };
    }

    private static bool? ParseSwitch(string value) => value.ToLowerInvariant() switch
    {
        "on" or "1" or "true" => true,
        "off" or "0" or "false" => false,
        _ => null,
    };
}
