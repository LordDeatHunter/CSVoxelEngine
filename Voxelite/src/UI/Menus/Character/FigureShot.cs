using System;
using System.Numerics;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>How a character is framed on the page, GL-free: the height above its feet in the middle of the frame, how many
/// blocks the frame is high, and how it is turned (<see cref="Turntable.Yaw"/>, <see cref="Turntable.Pitch"/>).</summary>
/// <param name="Aside">How far right of the body's middle, as it is seen, the middle of the frame is, blocks.</param>
public readonly record struct FigureShot(float Focus, float Span, float Yaw, float Pitch, float Aside = 0f)
{
    // The whole body with room for tall hair, and the ground it stands on
    private const float BodyFocus = 0.96f;
    private const float BodySpan = 2.5f;

    private const float TilePitch = 8f;

    // Depth is squeezed, so a close-up stays inside the UI pass's depth range
    private const float DepthShare = 0.25f;

    /// <summary>A tile's frame: close on what <paramref name="category"/> changes, from the side that shows it best on
    /// <paramref name="look"/> (eyewear from the side of the eye it is worn on).</summary>
    public static FigureShot Tile(CharacterCategory category, PlayerLook look) => category switch
    {
        CharacterCategory.Body => new(1.44f, 0.86f, -26f, TilePitch),
        CharacterCategory.Hair => new(1.55f, 0.92f, -38f, TilePitch),
        CharacterCategory.FacialHair => new(1.5f, 0.66f, -26f, 0f),
        CharacterCategory.Eyes => new(1.57f, 0.5f, -14f, 0f),
        CharacterCategory.Nose => new(1.54f, 0.42f, -35f, 0f),
        CharacterCategory.Mouth => new(1.49f, 0.4f, -14f, 0f),
        CharacterCategory.Ears => new(1.56f, 1f, -58f, 0f),
        CharacterCategory.Scars => Region(ScarRegion.Face),
        CharacterCategory.Eyewear => new(1.57f, 0.56f, look.EyewearSide == LookSide.Left ? -24f : 24f, 4f),
        CharacterCategory.Shirt => new(1.06f, 1.05f, -30f, TilePitch),
        CharacterCategory.Waist => new(0.76f, 0.66f, -12f, TilePitch),
        CharacterCategory.Socks => new(0.4f, 0.96f, -30f, TilePitch),
        CharacterCategory.Pants => new(0.44f, 1.12f, -30f, TilePitch),
        _ => new(0.14f, 0.56f, -36f, 16f),
    };

    /// <summary>The part of the body the scars of <paramref name="region"/> are on.</summary>
    public static FigureShot Region(ScarRegion region) => region switch
    {
        ScarRegion.Face => new(1.57f, 0.56f, -20f, 0f),
        ScarRegion.Torso => new(1.06f, 1.05f, -30f, TilePitch),
        ScarRegion.Arms => new(0.98f, 1.05f, -30f, TilePitch),
        _ => new(0.44f, 1.12f, -30f, TilePitch),
    };

    /// <summary>The frame of a scar's tile: its place, with the scar in the middle.</summary>
    public static FigureShot Tile(Scar scar)
    {
        var (span, yaw) = scar.Place switch
        {
            ScarPlace.Eye => (0.46f, 14f),
            ScarPlace.UnderEye => (0.42f, 22f),
            ScarPlace.Nose => (0.42f, 24f),
            ScarPlace.Cheek => (0.42f, 36f),
            ScarPlace.Lip => (0.4f, 16f),
            ScarPlace.Forehead or ScarPlace.Chin => (0.44f, 0f),
            ScarPlace.Neck => (0.44f, 0f),
            ScarPlace.Chest => (0.6f, 14f),
            ScarPlace.Abs => (0.66f, 14f),
            ScarPlace.Back => (0.8f, 180f),
            ScarPlace.UpperArm or ScarPlace.Forearm => (0.52f, 52f),
            ScarPlace.Hand => (0.4f, 60f),
            _ => (0.6f, 36f),
        };
        if (scar.Side == LookSide.Left) yaw = -yaw;
        var middle = ScarOverlap.MiddleOf(scar.Paint);
        return new FigureShot(middle.Y, span, yaw, 0f, Vector3.Transform(middle, Turn(yaw)).X);
    }

    private static Matrix4x4 Turn(float yaw) => Matrix4x4.CreateRotationY(MathF.PI + MathUtils.ToRadians(yaw));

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
               * Turn(Yaw)
               * Matrix4x4.CreateRotationX(MathUtils.ToRadians(Pitch))
               * Matrix4x4.CreateTranslation(-Aside, 0f, 0f)
               * Matrix4x4.CreateScale(scale, -scale, scale * DepthShare)
               * Matrix4x4.CreateTranslation(center.X, center.Y, 0f);
    }
}
