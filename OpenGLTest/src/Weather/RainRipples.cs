using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Particles;

namespace VoxelEngine.Weather;

/// <summary>
/// Rain dimpling open water around the eye, GL-free: the drops are drawn on the GPU (<c>PrecipitationRenderer</c>), so
/// the landings are sampled here instead, <see cref="WeatherConfig.RainRipplesPerSecond"/> a second at full rain over
/// random columns within <see cref="WeatherConfig.RainRippleRadiusBlocks"/> of the eye. A drop falls down its column
/// from the top of the precipitation box until a cell stops it (<see cref="RoofMap.StopsRain"/>, the same rule that
/// keeps the drawn drops out from under cover); when that cell is water it starts a small ripple
/// (<see cref="RippleSystem.Spawn"/>) at the water's top. A roof, a canopy, the ground or lava (a glowing fluid) takes
/// the drop without one. The weather is already mirrored to every client and the ripples are cosmetic, so singleplayer
/// and each client run it on their own and a headless server never does. Main thread only.
/// </summary>
public sealed class RainRipples
{
    private float _debt;

    /// <summary>
    /// One frame of <paramref name="rain"/> (0..1, the eye's local rain) around <paramref name="eye"/>: samples this
    /// frame's share of landings and spawns a ripple in <paramref name="ripples"/> for each that lands on water.
    /// Returns how many it spawned.
    /// </summary>
    public int Update(float deltaTime, float rain, Vector3 eye, ChunkManager chunks, RippleSystem ripples,
        Random? random = null)
    {
        if (!(rain > 1e-3f) || !(deltaTime > 0f))
        {
            _debt = 0f;
            return 0;
        }

        random ??= Random.Shared;
        _debt += MathUtils.Clamp01(rain) * WeatherConfig.RainRipplesPerSecond * deltaTime;
        var drops = (int)_debt;
        _debt -= drops;
        drops = Math.Min(drops, WeatherConfig.RainRipplesMaxPerFrame);

        var half = WeatherConfig.PrecipitationHeightBlocks * 0.5f;
        var top = MathUtils.FloorToInt(eye.Y + half);
        var bottom = MathUtils.FloorToInt(eye.Y - half);
        var spawned = 0;
        for (var i = 0; i < drops; i++)
        {
            // Uniform over the disc around the eye
            var angle = random.NextSingle() * MathF.Tau;
            var reach = WeatherConfig.RainRippleRadiusBlocks * MathF.Sqrt(random.NextSingle());
            var x = eye.X + MathF.Cos(angle) * reach;
            var z = eye.Z + MathF.Sin(angle) * reach;
            if (!TryLandOnWater(chunks, MathUtils.FloorToInt(x), MathUtils.FloorToInt(z), top, bottom, out var waterTop))
                continue;
            ripples.Spawn(new Vector3(x, waterTop, z), WeatherConfig.RainRippleStrength, WeatherConfig.RainRippleScale);
            spawned++;
        }

        return spawned;
    }

    /// <summary>
    /// Where a drop falling down column (<paramref name="x"/>, <paramref name="z"/>) from <paramref name="topY"/> to
    /// <paramref name="bottomY"/> lands, when it lands on water: the first cell that stops it
    /// (<see cref="RoofMap.StopsRain"/>) is a fluid that does not glow, and <paramref name="waterTop"/> is that
    /// column's water surface. False when it stops on anything else, falls through, or meets a cell not loaded.
    /// </summary>
    public static bool TryLandOnWater(ChunkManager chunks, int x, int z, int topY, int bottomY, out float waterTop)
    {
        waterTop = 0f;
        for (var y = topY; y >= bottomY; y--)
        {
            if (!chunks.TryGetCell(x, y, z, out var id, out _)) return false;
            if (!RoofMap.StopsRain(id)) continue;
            if (!BlockType.IsFluid(id) || BlockType.Emission[id] != 0) return false;
            waterTop = chunks.GetFluidColumnTopGlobal(x, y, z);
            return float.IsFinite(waterTop);
        }

        return false;
    }
}
