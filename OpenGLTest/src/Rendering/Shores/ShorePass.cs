using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Water.Shores;

namespace VoxelEngine.Rendering.Shores;

/// <summary>
/// Hands the shore field to the world programs: its two textures (<c>uShoreMap</c>, <c>uShoreLevel</c>), bound once for good, and
/// the uniforms of the wave clock (the shore block in test-fragment.glsl and test-vertex.glsl). Render thread only.
/// </summary>
internal sealed class ShorePass : IDisposable
{
    // Bound once in the constructor; nothing else binds them
    private const int MapUnit = 15, LevelUnit = 16;

    private readonly GL _gl;
    private readonly uint _map;
    private readonly uint _level;
    private readonly Vector4[] _waves = new Vector4[ShoreFluids.Max];
    private readonly Vector4[] _wash = new Vector4[ShoreFluids.Max];
    private readonly Vector4[] _body = new Vector4[ShoreFluids.Max];
    private readonly Vector4[] _damp = new Vector4[ShoreFluids.Max];
    private readonly Vector4[] _dampLook = new Vector4[ShoreFluids.Max];
    private readonly Vector4[] _dampGlow = new Vector4[ShoreFluids.Max];
    private Vector4 _eye;
    private float _swell = 1f;

    internal ShorePass(GL gl)
    {
        _gl = gl;
        _map = Create(InternalFormat.Rgba16f, PixelFormat.Rgba, PixelType.HalfFloat, GLEnum.Linear);
        _level = Create(InternalFormat.R32f, PixelFormat.Red, PixelType.Float, GLEnum.Nearest);
        gl.BindTexture(TextureTarget.Texture2D, 0);
        gl.BindTextureUnit(MapUnit, _map);
        gl.BindTextureUnit(LevelUnit, _level);
    }

    /// <summary>Where the shores round the eye are.</summary>
    internal ShoreField Field { get; } = new();

    private uint Create(InternalFormat format, PixelFormat pixels, PixelType type, GLEnum filter)
    {
        var texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        unsafe
        {
            _gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, ShoreField.Size, ShoreField.Size, 0, pixels, type, null);
        }

        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, 0);
        return texture;
    }

    /// <summary>The one-time part: the units of the textures and what never changes. The program must be bound.</summary>
    internal static void Init(Shader program)
    {
        program.SetUniform("uShoreMap", MapUnit);
        program.SetUniform("uShoreLevel", LevelUnit);
        program.SetUniform("uShoreSheetLift", ShoreConfig.SheetLiftBlocks);
    }

    /// <summary>Follows the world for this frame, before <see cref="RenderManager.BeginFrame"/>, which forgets the unit this binds on.</summary>
    internal void Update(World world)
    {
        var weather = world.WeatherNow;
        var eye = world.Camera.RenderEye;
        Field.Update(world.GetChunkManager(), eye);
        _eye = new Vector4(eye.X, eye.Z, ShoreConfig.FadeNearBlocks, ShoreConfig.FadeFarBlocks);
        _swell = 1f + ShoreConfig.RainSwell * weather.Precipitation + ShoreConfig.StormSwell * weather.Storm;
        var fluids = Field.Fluids.Profiles;
        for (var i = 0; i < fluids.Count; i++)
        {
            var profile = fluids[i].Profile;
            _waves[i] = new Vector4(profile.Every, profile.From, profile.Reach, profile.Height);
            _wash[i] = new Vector4(profile.Approach / profile.Every, (profile.Approach + profile.Wash) / profile.Every, profile.Foam, profile.Climb);
            _body[i] = new Vector4(profile.Thickness, 0f, 0f, 0f);
            var mark = profile.Mark;
            _damp[i] = new Vector4(mark.DryFastest, mark.DrySlowest, mark.Edge, mark.EdgeBlocks);
            _dampLook[i] = new Vector4(mark.Richness, mark.Sheen, mark.Darken, mark.Film);
            _dampGlow[i] = new Vector4(mark.Glow, mark.GlowShare);
        }

        Upload();
    }

    private void Upload()
    {
        _gl.ActiveTexture(TextureUnit.Texture0);
        foreach (var tile in Field.All)
        {
            if (!tile.UploadDue) continue;
            tile.UploadDue = false;
            int x = (tile.X & (ShoreField.Tiles - 1)) * ShoreSolver.Tile, z = (tile.Z & (ShoreField.Tiles - 1)) * ShoreSolver.Tile;
            _gl.BindTexture(TextureTarget.Texture2D, _map);
            _gl.TexSubImage2D<Half>(TextureTarget.Texture2D, 0, x, z, ShoreSolver.Tile, ShoreSolver.Tile, PixelFormat.Rgba,
                PixelType.HalfFloat, tile.Map);
            _gl.BindTexture(TextureTarget.Texture2D, _level);
            _gl.TexSubImage2D<float>(TextureTarget.Texture2D, 0, x, z, ShoreSolver.Tile, ShoreSolver.Tile, PixelFormat.Red,
                PixelType.Float, tile.Levels);
        }
    }

    /// <summary>The per-frame part. The program must be bound.</summary>
    internal void Apply(Shader program)
    {
        program.SetUniform("uShoreEye", _eye);
        program.SetUniform("uShoreSwell", _swell);
        program.SetUniformArray4("uShoreWaves", ShoreFluids.Max, _waves);
        program.SetUniformArray4("uShoreWash", ShoreFluids.Max, _wash);
        program.SetUniformArray4("uShoreBody", ShoreFluids.Max, _body);
        program.SetUniformArray4("uShoreDamp", ShoreFluids.Max, _damp);
        program.SetUniformArray4("uShoreDampLook", ShoreFluids.Max, _dampLook);
        program.SetUniformArray4("uShoreDampGlow", ShoreFluids.Max, _dampGlow);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_map);
        _gl.DeleteTexture(_level);
    }
}
