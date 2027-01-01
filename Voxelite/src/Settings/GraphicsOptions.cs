namespace VoxelEngine.Settings;

/// <summary>
/// Every graphics option at once: the values a <see cref="GraphicsPreset"/> fixes and the Graphics tab of the
/// settings page edits (<c>GameSettings.Graphics</c> reads and writes them as one). All of it is client-side
/// rendering: nothing here changes what the server simulates or what goes on the wire.
/// </summary>
/// <param name="Shadows">The shadow map pass.</param>
/// <param name="ShadowQuality">How the far shadow cascade is kept (<see cref="ShadowQualities"/>).</param>
/// <param name="Leaves">How canopy leaves look, a style of <see cref="VoxelEngine.Chunks.Meshing.LeafStyle"/>.</param>
/// <param name="FringeDistance">How far the fancy and balanced leaves' fringe fins draw (<see cref="VoxelEngine.Chunks.Meshing.FringeDistance"/>).</param>
/// <param name="Godrays">The light shafts through the canopy and clouds.</param>
/// <param name="ContactAo">The screen-space contact AO pass.</param>
/// <param name="LeafSway">The canopy wind's strength, 0 still.</param>
/// <param name="FloraPush">Whose bodies push plants aside, a level of <see cref="FloraPushLevels"/>.</param>
/// <param name="SunSize">The sun disc's angular radius, in degrees.</param>
/// <param name="SunGlow">The glow around the sun disc.</param>
/// <param name="Bloom">The bloom's strength, 0 skips the pass.</param>
/// <param name="CloudOpacity">The cloud layer's opacity, 0 skips the pass.</param>
/// <param name="WaterReflections">The planar water mirror.</param>
/// <param name="ReflectionIndex">The mirror's resolution, an index into <c>GameSettings.ReflectionScales</c>.</param>
/// <param name="WaterWaves">The water's wave normal strength.</param>
/// <param name="WaterRefraction">How far the water bends what is under it.</param>
/// <param name="WaterCaustics">The caustic net on submerged faces.</param>
/// <param name="WaterSunShafts">The underwater sun shafts, 0 skips the pass.</param>
/// <param name="RenderScale">The share of the window the world renders at (<see cref="RenderScales"/>), Auto first.</param>
/// <param name="FarDistance">How far the terrain past the real chunks draws (<see cref="FarDistances"/>).</param>
public readonly record struct GraphicsOptions(
    bool Shadows,
    int ShadowQuality,
    int Leaves,
    int FringeDistance,
    bool Godrays,
    bool ContactAo,
    float LeafSway,
    int FloraPush,
    float SunSize,
    float SunGlow,
    float Bloom,
    float CloudOpacity,
    bool WaterReflections,
    int ReflectionIndex,
    float WaterWaves,
    float WaterRefraction,
    float WaterCaustics,
    float WaterSunShafts,
    int RenderScale,
    int FarDistance);
