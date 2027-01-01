using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Rendering.Atmosphere;

/// <summary>
/// The view from inside the drawn cloud layer, GL-free: how deep the eye is inside the volume
/// <see cref="CloudRenderer"/> draws (<see cref="Depth"/>), read from the same baked coverage grid as
/// <see cref="CloudCover"/> and with the same padded layer heights as the mesh (<see cref="CloudField.LevelY"/>), so
/// "inside" means inside a drawn cloud, never merely at its height in a gap. <see cref="Target"/> turns that depth
/// into the in-cloud amount: 0 at a face, 1 from <see cref="SkyConfig.CloudMistFullDepthBlocks"/> in, which fades
/// the layer out (<see cref="LayerVisibility"/>, <see cref="CloudRenderer.Fade"/>) and the in-cloud mist in (<see cref="Veil"/>);
/// <see cref="Ease"/> smooths it over time so a teleport never pops. The rounded fillets are ignored: the eye is
/// measured against the blocky cells the mesh is carved from, which differs only within a corner radius of a face,
/// where the amount is near zero anyway.
/// </summary>
internal static class CloudInterior
{
    /// <summary>
    /// How far inside the drawn cloud volume <paramref name="eye"/> is, in blocks to the nearest face of the cells it
    /// is carved from (floor, its own column's top, or the side of a neighboring column that is open at the eye's
    /// height); 0 outside. Sideways only the eight neighbors count, so a depth beyond one cell is never reported,
    /// which is far past the full-depth point.
    /// </summary>
    public static float Depth(ReadOnlySpan<byte> coverage, int cells, Vector3 eye, Vector2 drift)
    {
        var uv = CloudCopies.FieldUv(eye.X, eye.Z, drift, SkyConfig.CloudFieldSize);
        var fx = uv.X * cells;
        var fz = uv.Y * cells;
        var i = MathUtils.FloorToInt(fx);
        var j = MathUtils.FloorToInt(fz);
        var level = CloudCover.LevelOfCell(coverage, cells, i, j);
        if (level == 0) return 0f;
        var depth = MathF.Min(eye.Y - CloudField.LevelY(0), CloudField.LevelY(level) - eye.Y);
        if (depth <= 0f) return 0f;

        // The eye's place inside its cell, in blocks from the low edges
        var cell = SkyConfig.CloudFieldSize / cells;
        var x = (fx - i) * cell;
        var z = (fz - j) * cell;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            if (Holds(coverage, cells, i + dx, j + dz, eye.Y)) continue;
            var ax = dx < 0 ? x : dx > 0 ? cell - x : 0f;
            var az = dz < 0 ? z : dz > 0 ? cell - z : 0f;
            depth = MathF.Min(depth, MathF.Sqrt(ax * ax + az * az));
        }

        return depth;
    }

    /// <summary>Whether field cell (<paramref name="i"/>, <paramref name="j"/>) is cloud at height <paramref name="y"/>.</summary>
    private static bool Holds(ReadOnlySpan<byte> coverage, int cells, int i, int j, float y)
    {
        var level = CloudCover.LevelOfCell(coverage, cells, i, j);
        return level > 0 && y > CloudField.LevelY(0) && y < CloudField.LevelY(level);
    }

    /// <summary>
    /// The in-cloud amount the eye eases toward, 0..1: none at a face, full from
    /// <see cref="SkyConfig.CloudMistFullDepthBlocks"/> in, scaled by how solid the player draws the clouds
    /// (<see cref="CloudCover.Blocking"/> of the opacity setting), so clouds turned off leave nothing to be inside.
    /// </summary>
    public static float Target(float depth, float opacity) =>
        MathUtils.SmoothStep(0f, SkyConfig.CloudMistFullDepthBlocks, depth) * CloudCover.Blocking(opacity);

    /// <summary>
    /// How much of the drawn layer shows at in-cloud amount <paramref name="amount"/>: 1 outside, 0 from
    /// <see cref="SkyConfig.CloudLayerHideAmount"/> on, smooth between, so entering fades the layer out rather than
    /// popping it.
    /// </summary>
    public static float LayerVisibility(float amount) =>
        1f - MathUtils.SmoothStep(0f, SkyConfig.CloudLayerHideAmount, amount);

    /// <summary>
    /// How much of a cloud surface <paramref name="distance"/> blocks from the eye shows: 0 at the eye, 1 from
    /// <see cref="SkyConfig.CloudNearFadeBlocks"/> out. The twin of cloud-fragment.glsl's near fade.
    /// </summary>
    public static float NearVisibility(float distance) =>
        MathUtils.SmoothStep(0f, SkyConfig.CloudNearFadeBlocks, distance);

    /// <summary>One frame's step of the eased in-cloud amount toward <paramref name="target"/>.</summary>
    public static float Ease(float current, float target, float dt) =>
        MathUtils.Clamp01(MathUtils.Damp(current, target, SkyConfig.CloudMistEaseRate, dt));

    /// <summary>
    /// The in-cloud mist at amount <paramref name="amount"/>, lit like the cloud layer: the drawn cloud shades a face
    /// from the display-space <paramref name="ambientSrgb"/> and sun (<paramref name="sunSrgb"/> at
    /// <paramref name="sunIntensity"/>), the same uniforms <see cref="CloudRenderer.Render"/> takes, so the mist
    /// follows the day, the dusk, the night and the weather exactly as the clouds do, lifted by
    /// <see cref="SkyConfig.CloudMistBrightness"/>. Its density and reach both grow with the amount, so the edge of a
    /// cloud is a thin haze and its core a whiteout.
    /// </summary>
    public static MistVeil Veil(float amount, Vector3 sunSrgb, float sunIntensity, Vector3 ambientSrgb)
    {
        if (amount <= 0f) return MistVeil.None;
        // cloud-fragment.glsl's light with the sun half on a face (the tone band is ~1 at a side face), lifted
        var light = Vector3.Min((ambientSrgb * 1.2f + sunSrgb * (sunIntensity * 0.28f)) * SkyConfig.CloudMistBrightness,
            Vector3.One);
        return new MistVeil(SkyConfig.CloudMistDensity * amount, ColorSpace.SrgbToLinear(light),
            SkyConfig.CloudMistMaxAmount * amount);
    }
}
