using System;
using System.Numerics;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>How a character is framed on the page, GL-free: the height above its feet in the middle of the frame, how many
/// blocks the frame is high, and how it is turned (<see cref="Turntable.Yaw"/>, <see cref="Turntable.Pitch"/>).</summary>
public readonly record struct FigureShot(float Focus, float Span, float Yaw, float Pitch)
{
    // The whole body with room for tall hair, and the ground it stands on
    private const float BodyFocus = 0.86f;
    private const float BodySpan = 2.3f;

    private const float TilePitch = 8f;

    // Depth is squeezed, so a close-up stays inside the UI pass's depth range
    private const float DepthShare = 0.25f;

    /// <summary>A tile's frame: close on what <paramref name="category"/> changes, from the side that shows it best.</summary>
    public static FigureShot Tile(CharacterCategory category) => category switch
    {
        CharacterCategory.Hair => new(1.55f, 0.92f, -38f, TilePitch),
        CharacterCategory.FacialHair => new(1.5f, 0.66f, -26f, 0f),
        CharacterCategory.Skin => new(1.44f, 0.86f, -26f, TilePitch),
        CharacterCategory.Eyes => new(1.57f, 0.5f, -14f, 0f),
        CharacterCategory.Shirt => new(1.06f, 1.05f, -30f, TilePitch),
        CharacterCategory.Pants => new(0.44f, 1.12f, -30f, TilePitch),
        _ => new(0.14f, 0.56f, -36f, 16f),
    };

    /// <summary>The preview's frame as <paramref name="turntable"/> stands: as near to its focus as it gets without showing more
    /// above or below than the whole body's frame does.</summary>
    public static FigureShot Preview(Turntable turntable)
    {
        var span = BodySpan / turntable.Zoom;
        var room = (BodySpan - span) * 0.5f;
        return new FigureShot(Math.Clamp(turntable.Focus, BodyFocus - room, BodyFocus + room), span, turntable.Yaw, turntable.Pitch);
    }

    /// <summary>Takes a character standing at the origin and facing -Z (in blocks, y up) to the canvas, seen in a frame of
    /// <paramref name="height"/> canvas units around <paramref name="center"/>.</summary>
    public Matrix4x4 ToCanvas(Vector2 center, float height)
    {
        var scale = height / Span;
        return Matrix4x4.CreateTranslation(0f, -Focus, 0f)
               * Matrix4x4.CreateRotationY(MathF.PI + MathUtils.ToRadians(Yaw))
               * Matrix4x4.CreateRotationX(MathUtils.ToRadians(Pitch))
               * Matrix4x4.CreateScale(scale, -scale, scale * DepthShare)
               * Matrix4x4.CreateTranslation(center.X, center.Y, 0f);
    }
}
