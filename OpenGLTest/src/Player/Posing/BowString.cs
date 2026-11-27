using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// Where a held bow's string runs and where the nocked arrow lies, GL-free: the renderer draws what this says, and the
/// tests hold it to its rules. The string runs from the upper limb tip to the nock to the lower tip; at rest the nock
/// sits midway between the tips (a straight string), and while drawn it follows the drawing hand by the draw's weight
/// (<see cref="BowPose.DrawWeight"/>), so the string pulls back into a V to the cheek and snaps straight on release.
/// </summary>
public static class BowString
{
    /// <summary>
    /// The string's three points in world space for a bow sprite drawn with <paramref name="sprite"/>
    /// (<see cref="HeldItemPose.SpriteMatrix"/>), the drawing hand's palm at <paramref name="drawHand"/> and the draw's
    /// weight <paramref name="draw"/>, 0 at rest to 1 at the cheek.
    /// </summary>
    public static (Vector3 Top, Vector3 Nock, Vector3 Bottom) Points(BowProfile bow, in Matrix4x4 sprite,
        Vector3 drawHand, float draw)
    {
        var top = Vector3.Transform(new Vector3(bow.StringTop, 0f), sprite);
        var bottom = Vector3.Transform(new Vector3(bow.StringBottom, 0f), sprite);
        var rest = (top + bottom) * 0.5f;
        return (top, Vector3.Lerp(rest, drawHand, MathUtils.Clamp01(draw)), bottom);
    }

    /// <summary>The string's thickness in world blocks: the bow's own (in sprite units) at the sprite's drawn size.</summary>
    public static float Thickness(BowProfile bow, in Matrix4x4 sprite) =>
        bow.StringThickness * Vector3.TransformNormal(Vector3.UnitX, sprite).Length();

    /// <summary>
    /// The model matrix that stretches a unit cube centered on the origin into a square rod of
    /// <paramref name="thickness"/> from <paramref name="from"/> to <paramref name="to"/>: one string segment. A segment
    /// of no length is a speck at <paramref name="from"/>.
    /// </summary>
    public static Matrix4x4 Segment(Vector3 from, Vector3 to, float thickness)
    {
        var along = to - from;
        var length = along.Length();
        if (length < 1e-5f)
            return Matrix4x4.CreateScale(thickness) * Matrix4x4.CreateTranslation(from);
        var forward = along / length;
        var side = Vector3.Cross(MathF.Abs(forward.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY, forward);
        side = Vector3.Normalize(side);
        var up = Vector3.Cross(forward, side);
        var basis = new Matrix4x4(
            side.X, side.Y, side.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            forward.X, forward.Y, forward.Z, 0f,
            0f, 0f, 0f, 1f);
        return Matrix4x4.CreateScale(thickness, thickness, length) * basis
            * Matrix4x4.CreateTranslation((from + to) * 0.5f);
    }

    /// <summary>Where a fully drawn bow is held in first person, from the eye: right, up and forward along the view.</summary>
    internal static readonly Vector3 FirstPersonBowOffset = new(0.1f, -0.1f, 0.95f);

    /// <summary>Where the nock comes to at a full draw in first person (right, up, forward from the eye): below and
    /// left of it, so the string's V and the nocked arrow run out across the view to the bow.</summary>
    internal static readonly Vector3 FirstPersonNockOffset = new(-0.1f, -0.13f, 0.38f);

    /// <summary>How far the drawn bow's chord leans its top to the right in first person, radians.</summary>
    internal const float FirstPersonTiltRadians = 0.3f;

    /// <summary>
    /// How much of the first-person bow presentation shows: the first-person share of <paramref name="backOffset"/>
    /// (the body's back shift, 0 from the shoulder camera and for a remote) times the draw's body weight
    /// (<see cref="BowPose.BodyWeight"/>). In first person the arms frame the drawn bow badly (it would sit edge-on
    /// beside the cheek, out of view), so the drawn bow, its nock and the nocked arrow move into view by this share.
    /// </summary>
    public static float FirstPersonWeight(float backOffset, float bodyWeight) =>
        MathUtils.Clamp01(backOffset / PlayerModel.FirstPersonBodyBack) * MathUtils.Clamp01(bodyWeight);

    /// <summary>
    /// <paramref name="held"/>, the bow's matrix in the hand, moved by <paramref name="weight"/>
    /// (<see cref="FirstPersonWeight"/>) to its first-person place before <paramref name="eye"/> looking along the unit
    /// <paramref name="aim"/>: <see cref="FirstPersonBowOffset"/>, seen side-on with its string chord upright (leaning
    /// <see cref="FirstPersonTiltRadians"/>) and its limbs bowed away from the drawing hand. A bow sprite is drawn with
    /// its limbs to the left of the chord from the bottom tip to the top one (the upper-left for a diagonal bow).
    /// </summary>
    public static Matrix4x4 FirstPersonDrawn(in Matrix4x4 held, BowProfile bow, Vector3 eye, Vector3 aim, float weight)
    {
        if (weight <= 0f || !Matrix4x4.Decompose(held, out var scale, out var rest, out var at)) return held;
        var (right, up) = ViewAxes(aim);
        var chordUp = MathF.Cos(FirstPersonTiltRadians) * up + MathF.Sin(FirstPersonTiltRadians) * right;
        // The limbs bow out to the right, away from the drawing hand
        var chordOut = Vector3.Normalize(Vector3.Cross(aim, chordUp));
        // The sprite's chord (bottom to top) and the side its limbs bow toward, as a basis with the sprite's normal
        var d = Vector2.Normalize(bow.StringTop - bow.StringBottom);
        var sprite = new Matrix4x4(
            d.X, d.Y, 0f, 0f,
            -d.Y, d.X, 0f, 0f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f);
        var outward = Vector3.Cross(chordUp, chordOut);
        var world = new Matrix4x4(
            chordUp.X, chordUp.Y, chordUp.Z, 0f,
            chordOut.X, chordOut.Y, chordOut.Z, 0f,
            outward.X, outward.Y, outward.Z, 0f,
            0f, 0f, 0f, 1f);
        var target = Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(sprite) * world);
        var place = FromView(eye, aim, FirstPersonBowOffset);
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rest, target, weight))
            * Matrix4x4.CreateTranslation(Vector3.Lerp(at, place, weight));
    }

    /// <summary>The point <paramref name="offset"/> (right, up, forward) from <paramref name="eye"/> looking along the
    /// unit <paramref name="aim"/>.</summary>
    public static Vector3 FromView(Vector3 eye, Vector3 aim, Vector3 offset)
    {
        var (right, up) = ViewAxes(aim);
        return eye + right * offset.X + up * offset.Y + aim * offset.Z;
    }

    // The view's right and up for a unit aim (straight up or down falls back to +X as the right)
    private static (Vector3 Right, Vector3 Up) ViewAxes(Vector3 aim)
    {
        var right = Vector3.Cross(aim, Vector3.UnitY);
        right = right.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(right);
        return (right, Vector3.Cross(right, aim));
    }

    /// <summary>
    /// The model matrix of the nocked arrow (<paramref name="ammoId"/>, drawn at <paramref name="scale"/>) while the
    /// bow is drawn: its tail on <paramref name="nock"/>, lying from there across the bow hand's palm at
    /// <paramref name="bowHand"/>, tip first, as it will fly (<see cref="ThrownProjectile.AlignedRotation"/>). Falls
    /// back to <paramref name="aim"/> when the nock sits on the palm.
    /// </summary>
    public static Matrix4x4 NockedArrow(Vector3 nock, Vector3 bowHand, Vector3 aim, float scale)
    {
        var across = bowHand - nock;
        var heading = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : aim;
        // The sprite's tail corner sits half its diagonal behind its center
        const float halfDiagonal = 0.70710678f;
        return Matrix4x4.CreateScale(scale) * ThrownProjectile.AlignedRotation(heading)
            * Matrix4x4.CreateTranslation(nock + heading * (halfDiagonal * scale));
    }
}
