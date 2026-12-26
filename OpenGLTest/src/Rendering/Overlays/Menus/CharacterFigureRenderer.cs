using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// Draws a character into a frame of the UI pass: the player's own meshes in their pose, through the ui program with its
/// light on (<c>uLight</c>), depth-tested among themselves and cut off at the frame. Frames never overlap, so they share one
/// depth clear. Render thread only.
/// </summary>
internal sealed class CharacterFigureRenderer(GL gl, UIRenderer ui)
{
    // Toward the light on the canvas (y down, z toward the viewer): from the upper left, in front; then how much of the
    // color a face turned right away from it loses
    private static readonly Vector4 Light = new(Vector3.Normalize(new Vector3(-0.5f, -0.75f, 0.65f)), 0.55f);

    // At this yaw a posed player faces -Z, as FigureShot expects
    private const float FacingYaw = -90f;

    private static readonly Vector3 Eye = new(0f, Camera.EyeHeight, 0f);

    private readonly int _light = ui.UiShader.GetUniformLocation("uLight");
    private readonly int _cutoff = ui.UiShader.GetUniformLocation("uAlphaCutoff");

    /// <summary>Clears the depth the figures test against; before the first one of a page, with no scissor on.</summary>
    internal void Begin() => ui.EnsureDepthCleared();

    /// <summary>Draws <paramref name="figure"/> posed by <paramref name="model"/> in <paramref name="frame"/>, no further out
    /// than <paramref name="clip"/>, standing on <paramref name="ground"/> when it is a block.</summary>
    /// <param name="tint">What its colors are dimmed by; white for not at all.</param>
    internal void Draw(PlayerFigures figures, PlayerFigure figure, PlayerModel model, in FigureShot shot, UiRect frame, UiRect clip,
        Rgba tint, ushort ground = 0)
    {
        var left = MathF.Max(frame.Left, clip.Left);
        var top = MathF.Max(frame.Top, clip.Top);
        var size = new Vector2(MathF.Min(frame.Right, clip.Right) - left, MathF.Min(frame.Bottom, clip.Bottom) - top);
        if (size.X <= 0f || size.Y <= 0f) return;

        var (x, y, width, height) = UiCanvas.ScissorRect(new Vector2(left, top) + ui.OverlayOffset, size, ui.Scale,
            ui.WindowSize, ui.FramebufferSize);
        var shader = ui.UiShader;
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(x, y, (uint)width, (uint)height);
        gl.Enable(EnableCap.DepthTest);
        shader.Use();
        shader.SetUniform(_light, Light);
        shader.SetUniform(_cutoff, PlayerFigure.HoleAlpha);
        try
        {
            DrawParts(figures, figure, model, tint, shot.ToCanvas(frame.Center, frame.Size.Y));
            if (ground != 0) DrawGround(ground, shot.ToCanvas(frame.Center, frame.Size.Y));
        }
        finally
        {
            // Every other ui draw must see the plain path
            shader.SetUniform(_light, Vector4.Zero);
            shader.SetUniform(_cutoff, 0f);
            gl.Disable(EnableCap.DepthTest);
            gl.Disable(EnableCap.ScissorTest);
        }
    }

    private void DrawParts(PlayerFigures figures, PlayerFigure figure, PlayerModel model, Rgba tint, in Matrix4x4 toCanvas)
    {
        figure.Drape(model, 0f, ArmorLook.None);
        foreach (var part in PlayerModel.AllParts)
        {
            var matrix = model.GetPartMatrix(part, Eye, FacingYaw, 0f) * toCanvas;
            if (figures.BodyOf(figure, part, ArmorLook.None) is { } body) ui.DrawMesh(body, matrix, tint, figure.Skin, srgb: true);
            foreach (var layer in figure.Layers)
                if (layer.Meshes.Parts.TryGetValue(part, out var mesh)) ui.DrawMesh(mesh, matrix, tint, layer.Texture, srgb: true);
        }
    }

    // A block under the feet, a little smaller than life so its corners stay in the frame as it turns
    private void DrawGround(ushort block, in Matrix4x4 toCanvas)
    {
        const float size = 0.8f;
        if (ui.BlockCubes.Get(block) is { } cube)
            ui.DrawMesh(cube, Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(0f, -size * 0.5f, 0f) * toCanvas,
                Rgba.White, ui.AtlasTexture, srgb: true);
    }
}
