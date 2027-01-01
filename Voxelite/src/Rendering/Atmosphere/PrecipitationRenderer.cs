using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Weather;

namespace VoxelEngine.Rendering.Atmosphere;

/// <summary>
/// Falling rain, snow and blown dust around the eye (precipitation-vertex/fragment.glsl): one draw a falling form,
/// every drop generated on the GPU from its vertex id (no vertex buffer), in a world-anchored box around the eye, as
/// many as the form's local strength asks of <see cref="WeatherConfig"/>'s maximum. A <see cref="RoofMap"/> around the
/// eye, rebuilt every <see cref="WeatherConfig.OcclusionRefreshSeconds"/> while anything falls and uploaded as a float
/// texture, keeps the drops out from under roofs, canopies and cave ceilings. Alpha-blended against the scene depth
/// without writing it. Render thread only.
/// </summary>
public sealed class PrecipitationRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _roofTexture;
    private readonly RoofMap _roof = new(WeatherConfig.PrecipitationRadiusBlocks);
    private double _roofBuiltAt = double.NegativeInfinity;
    private Vector3 _roofEye;
    private bool _disposed;

    // The falling forms' colors (sRGB hues, scaled to the sky's horizon at the given brightness) and opacities
    private static readonly Vector3 RainHue = ColorSpace.SrgbToLinear(new Vector3(0.7f, 0.76f, 0.85f));
    private static readonly Vector3 SnowHue = ColorSpace.SrgbToLinear(new Vector3(0.96f, 0.97f, 1f));
    private static readonly Vector3 DustHue = ColorSpace.SrgbToLinear(new Vector3(0.82f, 0.66f, 0.45f));

    public PrecipitationRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/precipitation-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/precipitation-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uRoof", 0);
        _shader.SetUniform("uRoofSize", (float)_roof.Size);
        // The drops need no attributes, but a core context draws only with a vertex array bound
        _vao = gl.GenVertexArray();

        _roofTexture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _roofTexture);
        unsafe
        {
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R32f, (uint)_roof.Size, (uint)_roof.Size, 0,
                PixelFormat.Red, PixelType.Float, null);
        }
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    /// <summary>
    /// Draws what falls at the eye (<paramref name="weather"/>) into the bound framebuffer, seen from
    /// <paramref name="eye"/> through <paramref name="viewProj"/> with the eye's <paramref name="right"/> and
    /// <paramref name="up"/>. <paramref name="horizonLinear"/> is the sky's horizon color the drops take their light
    /// from, <paramref name="flash"/> a lightning flash, <paramref name="wind"/> the unit downwind direction and
    /// <paramref name="time"/> the lighting clock. <paramref name="stopsRain"/> and <paramref name="terrainTop"/> (a
    /// column's terrain height, or null unknown) feed the roof map. The caller binds texture unit 0 for the roof and
    /// sets the blend and depth state; this rebinds the roof on unit 0.
    /// </summary>
    public void Render(Matrix4x4 viewProj, Vector3 eye, Vector3 right, Vector3 up, in LocalWeather weather,
        Vector3 horizonLinear, float flash, Vector2 wind, double time, Func<int, int, int, bool> stopsRain,
        Func<int, int, int?> terrainTop)
    {
        if (weather.Precipitation <= 1e-3f) return;
        UpdateRoof(eye, time, stopsRain, terrainTop);

        _shader.Use();
        _shader.SetUniform("uViewProj", viewProj);
        _shader.SetUniform("uCameraPos", eye);
        _shader.SetUniform("uCameraRight", right);
        _shader.SetUniform("uCameraUp", up);
        _shader.SetUniform("uTime", (float)(time % 3600.0));
        _shader.SetUniform("uBoxSize", WeatherConfig.PrecipitationRadiusBlocks * 2f);
        _shader.SetUniform("uBoxHeight", WeatherConfig.PrecipitationHeightBlocks);
        _shader.SetUniform("uRoofOrigin", new Vector2(_roof.OriginX, _roof.OriginZ));
        _gl.BindTexture(TextureTarget.Texture2D, _roofTexture);
        _gl.BindVertexArray(_vao);

        var light = 1f + flash * WeatherConfig.LightningSkyBoost;
        DrawForm(weather.Rain, WeatherConfig.RainDropsMax, WeatherConfig.RainFallSpeed, WeatherConfig.RainWindDrift,
            new Vector2(WeatherConfig.RainStreakWidth, WeatherConfig.RainStreakLength), streak: true, sway: 0f,
            new Vector4(SurfaceAtmosphere.TowardHue(horizonLinear, RainHue, 0.8f, 1.2f) * light, 0.42f), wind, time, 1f);
        DrawForm(weather.Snow, WeatherConfig.SnowFlakesMax, WeatherConfig.SnowFallSpeed, WeatherConfig.SnowWindDrift,
            new Vector2(WeatherConfig.SnowFlakeSize), streak: false, sway: 0.6f,
            new Vector4(SurfaceAtmosphere.TowardHue(horizonLinear, SnowHue, 0.9f, 1.9f) * light, 0.9f), wind, time, 2f);
        DrawForm(weather.Dust, WeatherConfig.DustMotesMax, WeatherConfig.DustFallSpeed, WeatherConfig.DustWindDrift,
            new Vector2(WeatherConfig.DustMoteSize), streak: false, sway: 0.3f,
            new Vector4(SurfaceAtmosphere.TowardHue(horizonLinear, DustHue, 0.9f, 1.3f) * light, 0.55f), wind, time, 3f);

        _gl.BindVertexArray(0);
    }

    private void DrawForm(float amount, int max, float fallSpeed, float drift, Vector2 size, bool streak, float sway,
        Vector4 color, Vector2 wind, double time, float seed)
    {
        var count = (int)(max * MathUtils.Clamp01(amount));
        if (count <= 0) return;
        var box = WeatherConfig.PrecipitationRadiusBlocks * 2.0;
        // The downwind travel in double, wrapped to the box so the float keeps its precision
        var travel = new Vector2((float)(wind.X * drift * time % box), (float)(wind.Y * drift * time % box));
        _shader.SetUniform("uFallSpeed", fallSpeed);
        _shader.SetUniform("uDrift", travel);
        _shader.SetUniform("uWindVelocity", wind * drift);
        _shader.SetUniform("uSize", size);
        _shader.SetUniform("uStreak", streak ? 1 : 0);
        _shader.SetUniform("uSway", sway);
        _shader.SetUniform("uSeed", seed);
        _shader.SetUniform("uColor", color);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(count * 6));
    }

    // Rebuilds and uploads the roof map when it is stale or the eye has moved away from where it was built
    private void UpdateRoof(Vector3 eye, double time, Func<int, int, int, bool> stopsRain, Func<int, int, int?> terrainTop)
    {
        var moved = Vector3.DistanceSquared(eye, _roofEye) > 9f;
        if (!moved && time - _roofBuiltAt < WeatherConfig.OcclusionRefreshSeconds && time >= _roofBuiltAt) return;
        _roofBuiltAt = time;
        _roofEye = eye;

        var half = WeatherConfig.PrecipitationHeightBlocks * 0.5f;
        var top = MathUtils.FloorToInt(eye.Y + half) + 1;
        var bottom = MathUtils.FloorToInt(eye.Y - half) - 1;
        // A column whose terrain stands over the box is covered all the way down (a cave under it)
        _roof.Rebuild(MathUtils.FloorToInt(eye.X), MathUtils.FloorToInt(eye.Z), top, bottom,
            (x, y, z) => (y == top && terrainTop(x, z) is { } t && t > top) || stopsRain(x, y, z));

        _gl.BindTexture(TextureTarget.Texture2D, _roofTexture);
        _gl.TexSubImage2D<float>(TextureTarget.Texture2D, 0, 0, 0, (uint)_roof.Size, (uint)_roof.Size, PixelFormat.Red,
            PixelType.Float, _roof.Floors);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteTexture(_roofTexture);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
