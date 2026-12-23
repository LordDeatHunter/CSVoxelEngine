using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// Draws the break that ends the loading screen (<see cref="LoadingMosaic"/>): the loading picture, copied off the
/// frame while it still covered the game, as tiles that come loose, in one instanced draw. Everything it holds (the
/// picture, the program, the instance buffer) is made for a break and released after it. Built by
/// <see cref="LoadingScreenRenderer"/>; render thread only.
/// </summary>
internal sealed class LoadingMosaicRenderer(GL gl, UIRenderer ui) : IDisposable
{
    // Corners (two vec4), move (vec4) and turn (vec4) per tile
    private const int FloatsPerTile = 16;
    private const float FocalLength = 700f;
    private const float EdgeWidth = 3f;

    private Shader? _shader;
    private uint _vao;
    private uint _instances;
    private float[] _tiles = [];
    private uint _picture;
    private Vector2 _pictureSize;
    private MosaicGrid _grid;

    /// <summary>Whether a loading picture has been taken to break.</summary>
    internal bool HasPicture => _picture != 0;

    /// <summary>Copies what the frame shows now (the loading screen's picture, before its card is drawn over it) and
    /// fixes the grid it will break into. Call it with framebuffer 0 bound for drawing.</summary>
    internal void TakePicture()
    {
        var size = ui.FramebufferSize;
        if (size.X < 1f || size.Y < 1f) return;
        if (_picture != 0 && size != _pictureSize)
        {
            gl.DeleteTexture(_picture);
            _picture = 0;
        }
        if (_picture == 0)
        {
            _picture = gl.GenTexture();
            _pictureSize = size;
            gl.BindTexture(TextureTarget.Texture2D, _picture);
            gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba8, (uint)size.X, (uint)size.Y);
            // Nearest when not shrunk: a tile at rest shows the picture's own pixels
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        }
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0);
        gl.BindTexture(TextureTarget.Texture2D, _picture);
        gl.CopyTexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, 0, 0, (uint)size.X, (uint)size.Y);
        gl.BindTexture(TextureTarget.Texture2D, 0);
        _grid = LoadingMosaic.GridFor(ui.ScreenSize);
        EnsureProgram();
    }

    /// <summary>Draws the tiles at <paramref name="progress"/> of the break over whatever the frame holds, inside a UI
    /// pass, and hands the pass back as it was.</summary>
    internal void Draw(float progress)
    {
        if (_picture == 0 || _shader == null) return;
        var canvas = ui.ScreenSize;
        var count = Fill(canvas, progress);
        if (count == 0) return;

        var culled = gl.IsEnabled(EnableCap.CullFace);
        gl.Disable(EnableCap.CullFace);
        gl.Disable(EnableCap.Blend);
        _shader.Use();
        _shader.SetUniform("uCanvas", canvas);
        gl.ActiveTexture(TextureUnit.Texture0);
        gl.BindTexture(TextureTarget.Texture2D, _picture);
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<float>(_tiles, 0, count * FloatsPerTile));
        gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 4, (uint)count);
        gl.BindVertexArray(0);
        gl.BindTexture(TextureTarget.Texture2D, 0);
        gl.Enable(EnableCap.Blend);
        if (culled) gl.Enable(EnableCap.CullFace);
        ui.UiShader.Use();
    }

    // Writes every tile that is still there: first the ones in place, then the loose ones, which pass over them
    private int Fill(Vector2 canvas, float progress)
    {
        var count = 0;
        for (var pass = 0; pass < 2; pass++)
        for (var row = 0; row < _grid.Rows; row++)
        for (var column = 0; column < _grid.Columns; column++)
        {
            var piece = LoadingMosaic.Piece(_grid, column, row, canvas, progress);
            if (piece.IsGone || (piece.Offset == Vector2.Zero) != (pass == 0)) continue;
            var at = count++ * FloatsPerTile;
            Write(at, LoadingMosaic.Corner(_grid, column, row), LoadingMosaic.Corner(_grid, column + 1, row));
            Write(at + 4, LoadingMosaic.Corner(_grid, column, row + 1), LoadingMosaic.Corner(_grid, column + 1, row + 1));
            _tiles[at + 8] = piece.Offset.X;
            _tiles[at + 9] = piece.Offset.Y;
            _tiles[at + 10] = piece.Scale;
            _tiles[at + 11] = piece.Seam;
            _tiles[at + 12] = piece.Spin;
            _tiles[at + 13] = piece.Tumble;
            _tiles[at + 14] = piece.Axis;
            _tiles[at + 15] = piece.Edge;
        }
        return count;
    }

    private void Write(int at, Vector2 left, Vector2 right)
    {
        _tiles[at] = left.X;
        _tiles[at + 1] = left.Y;
        _tiles[at + 2] = right.X;
        _tiles[at + 3] = right.Y;
    }

    // The program and the instance buffer, built while the picture still covers the frame so the break's first
    // frame pays for neither
    private void EnsureProgram()
    {
        if (_tiles.Length < _grid.Count * FloatsPerTile || _vao == 0)
        {
            ReleaseBuffers();
            _tiles = new float[_grid.Count * FloatsPerTile];
            _vao = gl.GenVertexArray();
            gl.BindVertexArray(_vao);
            _instances = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_tiles.Length * sizeof(float)), ReadOnlySpan<float>.Empty,
                BufferUsageARB.StreamDraw);
            for (uint i = 0; i < 4; i++)
            {
                gl.EnableVertexAttribArray(i);
                gl.VertexAttribPointer(i, 4, VertexAttribPointerType.Float, false, FloatsPerTile * sizeof(float),
                    (nint)(i * 4 * sizeof(float)));
                gl.VertexAttribDivisor(i, 1);
            }
            gl.BindVertexArray(0);
        }
        if (_shader != null) return;
        _shader = new Shader(gl, FileUtils.ReadFile("assets/shaders/mosaic-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/mosaic-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uPicture", 0);
        _shader.SetUniform("uFocal", FocalLength);
        _shader.SetUniform("uEdge", EdgeWidth);
        ui.UiShader.Use();
    }

    /// <summary>Frees everything a break held; the next one builds it again.</summary>
    internal void Release()
    {
        if (_picture == 0 && _shader == null && _vao == 0) return;
        if (_picture != 0) gl.DeleteTexture(_picture);
        _picture = 0;
        _shader?.Dispose();
        _shader = null;
        ReleaseBuffers();
        _tiles = [];
    }

    private void ReleaseBuffers()
    {
        if (_vao != 0) gl.DeleteVertexArray(_vao);
        if (_instances != 0) gl.DeleteBuffer(_instances);
        _vao = 0;
        _instances = 0;
    }

    public void Dispose() => Release();
}
