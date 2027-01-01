using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Map;
using VoxelEngine.Particles;

namespace VoxelEngine.Juice;

/// <summary>
/// GL-free rules of the sparkle where a drop was collected: a few faint pixel stars
/// (<see cref="FireParticleKind.Glint"/>) wink in the item's own color at the drop's last position. The color is the
/// rarity's above Common, else the mean of the item's sprite (<see cref="ToolShatter.ColorOf"/>), else the block's
/// top tile (<see cref="MapColors.ColorOf"/>), lifted so a dark item still shows and a gray one never glints white. Main thread only.
/// </summary>
public static class PickupSparkle
{
    /// <summary>Plays the sparkle of <paramref name="fx"/> through <paramref name="fire"/>.</summary>
    public static void Burst(FireParticleSystem fire, PickupFx fx, Random? random = null) =>
        fire.Glints(fx.Position, Tint(BaseColor(fx.ItemId, fx.Rarity)), JuiceConfig.PickupGlintCount,
            JuiceConfig.PickupGlintSpread, JuiceConfig.PickupGlintStagger, random);

    /// <summary>
    /// The sRGB color (0..1) a pickup of <paramref name="itemId"/> at <paramref name="rarity"/> sparkles in: the
    /// rarity's color above Common, else the item sprite's mean, else the block top's, else
    /// <see cref="JuiceConfig.PickupGlintFallbackColor"/>.
    /// </summary>
    public static Vector3 BaseColor(ushort itemId, Rarity rarity)
    {
        if (rarity != Rarity.Common)
        {
            var c = Rarities.Color(rarity);
            return new Vector3(c.R, c.G, c.B) / 255f;
        }
        var fallback = JuiceConfig.PickupGlintFallbackColor;
        var item = ItemRegistry.TryGet(itemId);
        if (item is { TexturePath.Length: > 0 }) return ToolShatter.ColorOf(item, fallback);
        var top = MapColors.ColorOf(itemId);
        return top == Vector3.Zero ? fallback : ColorSpace.LinearToSrgb(top);
    }

    /// <summary>
    /// The stars' sRGB tint for <paramref name="colorSrgb"/>, its hue kept: the chroma stretched by
    /// <see cref="JuiceConfig.PickupGlintSaturationBoost"/>, the brightest channel lifted toward
    /// <see cref="JuiceConfig.PickupGlintBrightness"/> (a gray only to <see cref="JuiceConfig.PickupGlintGrayBrightness"/>
    /// of it, since the stars are added light and a bright gray would glint white; by at most
    /// <see cref="JuiceConfig.PickupGlintMaxLift"/>), then mixed <see cref="JuiceConfig.PickupGlintWhiten"/> toward
    /// white. Black takes the fallback color.
    /// </summary>
    public static (byte R, byte G, byte B) Tint(Vector3 colorSrgb)
    {
        var peak = MathF.Max(colorSrgb.X, MathF.Max(colorSrgb.Y, colorSrgb.Z));
        var source = peak > 1e-4f ? colorSrgb : JuiceConfig.PickupGlintFallbackColor;
        var mean = (source.X + source.Y + source.Z) / 3f;
        source = Vector3.Clamp(new Vector3(mean) + (source - new Vector3(mean)) * JuiceConfig.PickupGlintSaturationBoost,
            Vector3.Zero, Vector3.One);
        peak = MathF.Max(source.X, MathF.Max(source.Y, source.Z));
        if (peak <= 1e-4f) source = new Vector3(peak = 1e-3f);
        var low = MathF.Min(source.X, MathF.Min(source.Y, source.Z));
        var saturation = (peak - low) / peak;
        var target = JuiceConfig.PickupGlintBrightness * MathUtils.Lerp(JuiceConfig.PickupGlintGrayBrightness, 1f, saturation);
        var lifted = source * MathF.Min(target / peak, JuiceConfig.PickupGlintMaxLift);
        var tint = Vector3.Lerp(lifted, Vector3.One, JuiceConfig.PickupGlintWhiten);
        return (ToByte(tint.X), ToByte(tint.Y), ToByte(tint.Z));
    }

    private static byte ToByte(float unit) => (byte)Math.Clamp((int)MathF.Round(unit * 255f), 0, 255);
}
