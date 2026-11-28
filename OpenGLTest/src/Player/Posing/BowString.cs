using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// Where a held bow's string runs and where the nocked arrow lies, GL-free: the renderer draws what this says, and the
/// tests hold it to its rules. The string runs from the upper limb tip to the nock to the lower tip; at rest the nock
/// sits midway between the tips (a straight string), and while drawn it follows the drawing hand by the draw's weight
/// (<see cref="BowPose.DrawWeight"/>), so the string pulls back into a V to the jaw and snaps straight on release. The bow itself
/// is stood up on the aim in the bow hand, the left (<see cref="Held"/>).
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

    /// <summary>The string's thickness in world blocks: the bow's own (in sprite units) at the sprite's drawn size,
    /// thinned by the first-person share <paramref name="firstPerson"/>.</summary>
    public static float Thickness(BowProfile bow, in Matrix4x4 sprite, float firstPerson = 0f) =>
        bow.StringThickness * Vector3.TransformNormal(Vector3.UnitX, sprite).Length()
        * MathUtils.Lerp(1f, FirstPersonStringShare, MathUtils.Clamp01(firstPerson));

    // The string runs right past the eye in first person, where its own thickness would read as a plank
    private const float FirstPersonStringShare = 0.5f;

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

    // How far the drawn bow's chord leans its top over, radians, toward the bow hand's own side (the left): an archer
    // cants the bow away from the face, and before the camera too it leans to the right, off the crosshair
    private const float ThirdPersonCant = -0.14f;
    private const float FirstPersonCant = -0.3f;
    // How far the bow is turned about its chord before the camera, radians, so its flat is seen instead of its edge
    private const float FirstPersonTurn = 0.2f;
    // Before the camera the bow also stands tipped forward, radians: its tips curl back toward the eye, and upright
    // the upper limb would be seen nearly end-on
    private const float FirstPersonRock = 0.4f;
    // The bow is shown a little smaller before the camera, where its full size would fill the view
    private const float FirstPersonScale = 0.75f;
    // A fully bent bow: its tips drawn this much closer together and its belly this much deeper
    private const float FlexSquash = 0.07f;
    private const float FlexDeepen = 0.22f;
    // How far the bow rocks forward about its grip on a release, radians
    private const float KickRadians = 0.5f;

    /// <summary>
    /// <paramref name="held"/>, the bow's matrix carried in the hand, raised by <paramref name="weight"/>
    /// (<see cref="BowPose.BodyWeight"/>) into the shooting hold for the unit <paramref name="aim"/>: its grip
    /// (<see cref="BowProfile.Grip"/>) on the bow hand's fist at <paramref name="fist"/> (the left hand's, so a bow
    /// carried in the right is passed over as it comes up), its chord upright (canted a
    /// little) and its limbs bowed out along the aim, so the string faces the archer. <paramref name="firstPerson"/>
    /// turns it to show its flat to the camera, <paramref name="tension"/> (<see cref="BowPose.Tension"/>) bends it
    /// (the tips come together and back) and <paramref name="kick"/> (<see cref="BowPose.Kick"/>) rocks it forward
    /// about the grip. A bow sprite is drawn
    /// with its limbs to the left of the chord from the bottom tip to the top one (the upper-left for a diagonal bow).
    /// </summary>
    public static Matrix4x4 Held(in Matrix4x4 held, BowProfile bow, Vector3 fist, Vector3 aim, float weight,
        float firstPerson, float tension, float kick)
    {
        if (weight <= 0f || !Matrix4x4.Decompose(held, out var scale, out var rest, out _)) return held;
        var (right, up) = ViewAxes(aim);
        var bowSide = -right;
        var target = Quaternion.Slerp(Facing(bow, aim, bowSide, up, ThirdPersonCant, 0f, kick * KickRadians),
            Facing(bow, aim, bowSide, up, FirstPersonCant, FirstPersonTurn, kick * KickRadians + FirstPersonRock), MathUtils.Clamp01(firstPerson));
        var shown = MathUtils.Lerp(1f, FirstPersonScale, MathUtils.Clamp01(firstPerson) * MathUtils.Clamp01(weight));
        var posed = Flex(bow, tension) * Matrix4x4.CreateScale(scale * shown)
            * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rest, target, MathUtils.Clamp01(weight)));
        var grip = new Vector3(bow.Grip, 0f);
        var at = Vector3.Lerp(Vector3.Transform(grip, held), fist, MathUtils.Clamp01(weight));
        return posed * Matrix4x4.CreateTranslation(at - Vector3.Transform(grip, posed));
    }

    // The sprite's chord (bottom tip to top) and the side its limbs bow toward, as a basis with the sprite's normal
    private static Matrix4x4 SpriteBasis(BowProfile bow)
    {
        var d = Vector2.Normalize(bow.StringTop - bow.StringBottom);
        return new Matrix4x4(
            d.X, d.Y, 0f, 0f,
            -d.Y, d.X, 0f, 0f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f);
    }

    // The rotation that stands the sprite's chord up (leaning cant toward right) with its limbs out along the aim,
    // turned by turn about the chord and rocked forward by rock
    private static Quaternion Facing(BowProfile bow, Vector3 aim, Vector3 right, Vector3 up, float cant, float turn,
        float rock)
    {
        var limbsOut = MathF.Cos(turn) * aim + MathF.Sin(turn) * right;
        var chordUp = MathF.Cos(cant) * up + MathF.Sin(cant) * right;
        chordUp = Vector3.Normalize(chordUp - limbsOut * Vector3.Dot(chordUp, limbsOut));
        (chordUp, limbsOut) = (MathF.Cos(rock) * chordUp + MathF.Sin(rock) * limbsOut,
            MathF.Cos(rock) * limbsOut - MathF.Sin(rock) * chordUp);
        var normal = Vector3.Cross(chordUp, limbsOut);
        var world = new Matrix4x4(
            chordUp.X, chordUp.Y, chordUp.Z, 0f,
            limbsOut.X, limbsOut.Y, limbsOut.Z, 0f,
            normal.X, normal.Y, normal.Z, 0f,
            0f, 0f, 0f, 1f);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(SpriteBasis(bow)) * world));
    }

    // The bend of a drawn bow in the sprite's own space, about its grip: squashed along the chord, deepened across it
    private static Matrix4x4 Flex(BowProfile bow, float tension)
    {
        var t = MathUtils.Clamp01(tension);
        if (t <= 0f) return Matrix4x4.Identity;
        var basis = SpriteBasis(bow);
        var grip = new Vector3(bow.Grip, 0f);
        return Matrix4x4.CreateTranslation(-grip) * Matrix4x4.Transpose(basis)
            * Matrix4x4.CreateScale(1f - FlexSquash * t, 1f + FlexDeepen * t, 1f) * basis
            * Matrix4x4.CreateTranslation(grip);
    }

    /// <summary>Where the nocked arrow crosses the bow drawn with <paramref name="sprite"/>, in the world: just above
    /// the grip, on the bow hand.</summary>
    public static Vector3 ArrowRest(BowProfile bow, in Matrix4x4 sprite)
    {
        var chord = Vector2.Normalize(bow.StringTop - bow.StringBottom);
        return Vector3.Transform(new Vector3(bow.Grip + chord * ArrowRestAboveGrip, 0f), sprite);
    }

    // How far above the grip the arrow crosses the bow, in sprite units
    private const float ArrowRestAboveGrip = 0.06f;

    /// <summary>The point <paramref name="offset"/> (right, up, forward) from <paramref name="eye"/> looking along the
    /// unit <paramref name="aim"/>.</summary>
    public static Vector3 FromView(Vector3 eye, Vector3 aim, Vector3 offset)
    {
        var (right, up) = ViewAxes(aim);
        return eye + right * offset.X + up * offset.Y + aim * offset.Z;
    }

    // The view's right and up for a unit aim (straight up or down falls back to +X as the right)
    internal static (Vector3 Right, Vector3 Up) ViewAxes(Vector3 aim)
    {
        var right = Vector3.Cross(aim, Vector3.UnitY);
        right = right.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(right);
        return (right, Vector3.Cross(right, aim));
    }

    /// <summary>
    /// The model matrix of the nocked arrow (the item <paramref name="ammoId"/>) while the bow is drawn: its tail on
    /// <paramref name="nock"/>, lying from there across the bow at <paramref name="rest"/>
    /// (<see cref="ArrowRest"/>), tip first and at the size it will fly at
    /// (<see cref="ThrownProjectile.AlignedRotation"/>, <see cref="ThrownProjectile.ScaleOf"/>). Falls back to
    /// <paramref name="aim"/> when the nock sits on the rest.
    /// </summary>
    public static Matrix4x4 NockedArrow(Vector3 nock, Vector3 rest, Vector3 aim, ushort ammoId)
    {
        var across = rest - nock;
        var heading = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : aim;
        // The tail is as far behind the center as the tip is ahead of it
        return Matrix4x4.CreateScale(ThrownProjectile.ScaleOf(ammoId)) * ThrownProjectile.AlignedRotation(heading)
            * Matrix4x4.CreateTranslation(nock + heading * ThrownProjectile.TipReach(ammoId));
    }
}
