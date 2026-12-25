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
/// is always in the left hand: carried low across the body at rest and stood up on the aim by the draw
/// (<see cref="Held"/>).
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
    // cants the bow away from the face
    private const float DrawnCant = -0.14f;
    // A fully bent bow: its tips drawn this much closer together and its belly this much deeper
    private const float FlexSquash = 0.07f;
    private const float FlexDeepen = 0.22f;
    // How far the bow rocks forward about its grip on a release, radians
    private const float KickRadians = 0.5f;
    // Carried at rest the bow lies low across the front of the body in the left hand, nearly ready: its upper limb out
    // to the right, up and forward, its belly to the front and down, the string toward the body (right, up, forward)
    private static readonly Vector3 CarryChord = new(0.7f, 0.45f, 0.4f);
    private static readonly Vector3 CarryBelly = new(0.1f, -0.5f, 0.85f);

    /// <summary>
    /// A held bow's matrix, from <paramref name="held"/> (its display matrix in the hand, which gives its size), its
    /// grip (<see cref="BowProfile.Grip"/>) always on the left fist at <paramref name="fist"/>. At rest it is carried
    /// nearly ready: lying low across the front of the body (<paramref name="front"/>, the body's level facing), its
    /// upper limb out to the right and up, the string toward the body. <paramref name="weight"/>
    /// (<see cref="BowPose.BodyWeight"/>) raises it into the shooting hold for the unit <paramref name="aim"/>: its
    /// chord upright (canted a little) and its limbs bowed out along the aim, so the string faces the archer.
    /// <paramref name="tension"/> (<see cref="BowPose.Tension"/>) bends it
    /// (the tips come together and back) and <paramref name="kick"/> (<see cref="BowPose.Kick"/>) rocks it forward
    /// about the grip. A bow sprite is drawn
    /// with its limbs to the left of the chord from the bottom tip to the top one (the upper-left for a diagonal bow).
    /// </summary>
    public static Matrix4x4 Held(in Matrix4x4 held, BowProfile bow, Vector3 fist, Vector3 front, Vector3 aim,
        float weight, float tension, float kick)
    {
        if (!Matrix4x4.Decompose(held, out var scale, out _, out _)) return held;
        if (bow.Fork) return HeldFork(bow, scale, fist, front, aim, weight, kick);
        var (frontRight, frontUp) = ViewAxes(front);
        var rest = Orient(bow, frontRight * CarryChord.X + frontUp * CarryChord.Y + front * CarryChord.Z,
            frontRight * CarryBelly.X + frontUp * CarryBelly.Y + front * CarryBelly.Z);
        var (right, up) = ViewAxes(aim);
        var rock = kick * KickRadians;
        var chordUp = MathF.Cos(DrawnCant) * up - MathF.Sin(DrawnCant) * right;
        var drawn = Orient(bow, MathF.Cos(rock) * chordUp + MathF.Sin(rock) * aim,
            MathF.Cos(rock) * aim - MathF.Sin(rock) * chordUp);
        var posed = Flex(bow, tension) * Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rest, drawn, MathUtils.Clamp01(weight)));
        return posed * Matrix4x4.CreateTranslation(fist - Vector3.Transform(new Vector3(bow.Grip, 0f), posed));
    }

    // Carried at rest a slingshot is held low before the body, its fork up and tipped forward, the handle down and back
    private static readonly Vector3 ForkCarryHandle = new(0f, -0.6f, -0.8f);

    /// <summary>
    /// A held slingshot's matrix (<see cref="BowProfile.Fork"/>): its grip on the left fist at <paramref name="fist"/>,
    /// carried at rest low before the body with the fork up and tipped forward, and raised by <paramref name="weight"/>
    /// upright on the aim with the fork facing the shooter (the prong tips across the view, the handle straight down), so
    /// the band runs back from the tips to the pouch in the string hand. <paramref name="kick"/> tips the fork forward
    /// about the grip as the band lets go. Its frame never bends: the band stretches instead. The sprite's prong tips are
    /// <see cref="BowProfile.StringBottom"/> on the right and <see cref="BowProfile.StringTop"/> on the left, the handle
    /// below them (the left of the chord from the bottom tip to the top one).
    /// </summary>
    private static Matrix4x4 HeldFork(BowProfile bow, Vector3 scale, Vector3 fist, Vector3 front, Vector3 aim,
        float weight, float kick)
    {
        var (frontRight, frontUp) = ViewAxes(front);
        var rest = Orient(bow, -frontRight,
            frontRight * ForkCarryHandle.X + frontUp * ForkCarryHandle.Y + front * ForkCarryHandle.Z);
        var (right, up) = ViewAxes(aim);
        var rock = kick * KickRadians;
        var drawn = Orient(bow, -right, -MathF.Cos(rock) * up - MathF.Sin(rock) * aim);
        var posed = Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rest, drawn, MathUtils.Clamp01(weight)));
        return posed * Matrix4x4.CreateTranslation(fist - Vector3.Transform(new Vector3(bow.Grip, 0f), posed));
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

    // The rotation that lays the sprite's chord (bottom tip to top) along chordUp with its limbs bowed out toward
    // limbsOut, as near as a direction square to the chord can be
    private static Quaternion Orient(BowProfile bow, Vector3 chordUp, Vector3 limbsOut)
    {
        chordUp = Vector3.Normalize(chordUp);
        limbsOut = Vector3.Normalize(limbsOut - chordUp * Vector3.Dot(limbsOut, chordUp));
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

    // How far apart the arrows of a volley lie on the string, in blocks, closer than they fly
    private const float NockedSpacing = 0.09f;

    /// <summary>How far beside the string's nock arrow <paramref name="index"/> of <paramref name="bow"/>'s volley lies
    /// while it is drawn along the unit <paramref name="aim"/>; nothing for a bow that shoots one.</summary>
    public static Vector3 NockedOffset(BowProfile bow, int index, Vector3 aim) =>
        ViewAxes(aim).Right * BowProfile.OffsetOf(index, bow.Arrows, NockedSpacing);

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
    /// <paramref name="aim"/> when the nock sits on the rest. A slingshot's shot (<paramref name="seated"/>) sits
    /// centered in the pouch on the nock instead.
    /// </summary>
    public static Matrix4x4 NockedArrow(Vector3 nock, Vector3 rest, Vector3 aim, ushort ammoId, bool seated = false)
    {
        var across = rest - nock;
        var heading = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : aim;
        // The tail is as far behind the center as the tip is ahead of it
        var center = seated ? nock : nock + heading * ThrownProjectile.TipReach(ammoId);
        return Matrix4x4.CreateScale(ThrownProjectile.ScaleOf(ammoId)) * ThrownProjectile.AlignedRotation(heading)
            * Matrix4x4.CreateTranslation(center);
    }
}
