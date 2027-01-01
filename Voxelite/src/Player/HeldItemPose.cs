using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Interaction;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Player;

/// <summary>
/// The held item's sizing and the one definition of its model matrix, GL-free. The game's held item
/// (<c>PlayerPasses.RenderHeldItem</c>), the slice trail and DevStudio all pose the held shape
/// through this class, so none of them can drift from what is drawn.
/// </summary>
public static class HeldItemPose
{
    // Held-item sizing, in blocks. The sprite is unit-sized and the cube is full-block;
    // both are shrunk to sit in the palm. The grips lift the shape just clear of the
    // forearm with a nudge outward (+X, away from the body) and forward (-Z).
    // RenderManager re-exports them so DevStudio can show and tune the same defaults
    // the game ships.
    internal const float HeldItemScale = 0.5f;
    internal static readonly Vector3 HeldItemGrip = new(0.03f, 0.10f, -0.04f);
    internal const float HeldBlockScale = 0.38f;
    internal static readonly Vector3 HeldBlockGrip = new(0.08f, 0.10f, -0.02f);

    // A bucket's size in the hand, where its bail (models/block/bucket.json) is over the model's center, and where
    // the fingers hold it
    private const float HeldBucketScale = 0.5f;
    internal const float BailHeight = 14f / 16f - 0.5f;
    private static readonly Vector3 BailGrip = new(0f, 0.02f, -0.04f);

    // How far a bucket is brought into the first-person view: right (left of the fist when negative), up and forward
    private static readonly Vector3 BucketViewShift = new(-0.07f, 0.22f, 0.08f);

    /// <summary>
    /// The held-item model matrix: uniform scale, the item's display transform, the grip nudge,
    /// then the hand anchor. Shared by the game's held item and DevStudio so the
    /// preview can never drift from what the game draws. Blocks pass
    /// <see cref="Matrix4x4.Identity"/> as <paramref name="displayTransform"/>: their shape is
    /// the block's own baked model, not a display-configured sprite.
    /// </summary>
    internal static Matrix4x4 Pose(Matrix4x4 hand, Matrix4x4 displayTransform, float scale, Vector3 grip) =>
        Matrix4x4.CreateScale(scale) * displayTransform * Matrix4x4.CreateTranslation(grip) * hand;

    /// <summary>
    /// The model matrix the held sprite of <paramref name="type"/> is drawn with in
    /// <paramref name="player"/>'s right hand (the left one when <paramref name="offhand"/>): the hand anchor at the given eye, look and first-person
    /// back offset, the item's display transform with the pose's rotation offset, and the shipped
    /// sprite scale and grip. The one definition of the drawn sprite's matrix.
    /// </summary>
    internal static Matrix4x4 SpriteMatrix(PlayerModel player, Item type, Vector3 eye, float yawDeg,
        float pitchDeg, float backOffset, bool offhand = false)
    {
        // The open book is not in a fist: it lies on the open hand before the reader (BookPose). Only one is ever open,
        // so with a book in either hand the second is shrunk to nothing
        if (Magic.Book.HeldBook.IsAny(type))
            return player.Book.InLeftHand == offhand
                ? BookPose.MeshMatrix(player.Book.Frame(eye, yawDeg, pitchDeg))
                : Matrix4x4.CreateScale(0f);
        if (Mining.IsPickaxe(type))
        {
            var forearm = player.GetPartMatrix(offhand ? "ForearmL" : "ForearmR", eye, yawDeg, pitchDeg, backOffset);
            return PickaxeMotion.Held(player, forearm, type.DisplayMatrix(), yawDeg, pitchDeg, offhand,
                HeldItemScale, HeldItemGrip);
        }
        var hand = offhand ? player.GetOffhandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg)
            : player.GetHandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg);
        if (type.HangsInHand)
        {
            // A drink takes it back into the fist, which brings it to the mouth
            var drinks = type.UsePose == Content.Blocks.UsePose.Drink && player.ArmsSwapped == offhand;
            var hung = BailMatrix(hand, yawDeg, pitchDeg, backOffset * (drinks ? 1f - player.Eating.Weight : 1f), offhand);
            return drinks ? player.Eating.Raised(hung, yawDeg) : hung;
        }
        var swing = offhand ? Vector3.Zero : player.HeldItemRotationOffset;
        var sprite = SpriteSpace(player, type, offhand);
        if (player.Eating.Weight > 0f && player.ArmsSwapped == offhand
            && type.UsePose is Content.Blocks.UsePose.Eat or Content.Blocks.UsePose.Drink)
            return sprite * player.Eating.Held(hand, type.DisplayMatrix(swing), pitchDeg, offhand, HeldItemScale, HeldItemGrip);
        if (type.UsePose == Content.Blocks.UsePose.Wrap && player.ArmsSwapped == offhand)
            return sprite * player.Wrap.Held(hand, type.DisplayMatrix(swing), HeldItemScale, HeldItemGrip);
        var held = sprite * Pose(hand, type.DisplayMatrix(swing), HeldItemScale, HeldItemGrip);
        var guard = player.GuardRotationOffset(offhand);
        if (guard != Vector3.Zero)
            held = Turned(held, sprite * Pose(hand, type.DisplayMatrix(swing + guard), HeldItemScale, HeldItemGrip), hand,
                HeldItemGrip, GuardGrip(player, offhand, HeldItemGrip));
        if (type.Bow is { } bow)
            held = BowMatrix(player, bow, held, hand, eye, yawDeg, pitchDeg, backOffset, offhand);
        if (!type.ThrowAligned) return held;

        var aim = Vector3Utils.FromYawPitch(yawDeg, pitchDeg);
        return Aimed(held, hand, player.ThrowAimWeight(offhand), aim, HeldItemScale * type.DisplayScale, HeldItemGrip,
            FirstPersonAimShift(Vector3.Transform(HeldItemGrip, hand) - eye, aim, backOffset));
    }

    /// <summary>
    /// The sprite-space part of the matrix <paramref name="type"/> is drawn with in <paramref name="player"/>'s hand
    /// (the left one when <paramref name="offhand"/>), before its display transform: for a blade
    /// (<see cref="Item.Blade"/>) the sprite moved onto its grip and turned about its length by its hold and by the
    /// swing's wrist turn (<see cref="EdgeTwist"/>, the main hand only); nothing for any other item. The game's held
    /// item, the slice trail and DevStudio all take it from here.
    /// </summary>
    internal static Matrix4x4 SpriteSpace(PlayerModel player, Item type, bool offhand) =>
        type.Blade is { } blade ? blade.SpriteSpace(offhand ? 0f : EdgeTwist(blade, player.Blade)) : Matrix4x4.Identity;

    /// <summary>
    /// How far the wrist turns <paramref name="blade"/> about its own length in the swing <paramref name="frame"/>, in
    /// radians: every swing leads with one side of the sprite as it is held at rest (<see cref="BladeSwingFrame.LeadingEdge"/>),
    /// so a single-edged blade whose sharp side (as held, <see cref="BladeHold.HeldEdge"/>) is the other one is turned
    /// half round as the arm winds up and back as it recovers (by the swing's stroke, so it never snaps), and its edge
    /// leads the blow. A double-edged blade, and any swing that names no leading side, is never turned.
    /// </summary>
    internal static float EdgeTwist(BladeHold blade, in BladeSwingFrame frame) =>
        blade.HeldEdge != 0 && frame.LeadingEdge != 0 && blade.HeldEdge != frame.LeadingEdge
            ? MathF.PI * frame.Stroke
            : 0f;

    /// <summary>
    /// A held bow's matrix (<see cref="BowString.Held"/>) for <paramref name="held"/>, its display matrix in
    /// <paramref name="hand"/>: in the left fist (<see cref="BowFist"/>), carried low across the body's front at rest
    /// and raised onto the aim by <paramref name="player"/>'s draw.
    /// </summary>
    internal static Matrix4x4 BowMatrix(PlayerModel player, BowProfile bow, in Matrix4x4 held, in Matrix4x4 hand,
        Vector3 eye, float yawDeg, float pitchDeg, float backOffset, bool offhand) =>
        BowString.Held(held, bow, BowFist(player, hand, eye, yawDeg, pitchDeg, backOffset, offhand),
            Vector3Utils.FromYawPitch(yawDeg, 0f), Vector3Utils.FromYawPitch(yawDeg, pitchDeg),
            player.Bow.BodyWeight(), player.Bow.Tension(), player.Bow.Kick());

    /// <summary>
    /// Where the fist that holds a bow is: always the left one (<see cref="BowPose"/>), which is
    /// <paramref name="hand"/> itself for a bow in the offhand slot and the other hand's anchor for the selected one.
    /// </summary>
    internal static Vector3 BowFist(PlayerModel player, in Matrix4x4 hand, Vector3 eye, float yawDeg, float pitchDeg,
        float backOffset, bool offhand) =>
        offhand ? hand.Translation : player.GetOffhandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg).Translation;

    /// <summary>
    /// A held item turned in the hand by a raised guard: <paramref name="turned"/>, its matrix with the guard's turn
    /// added to the display rotation, moved so the spot of the item the palm of <paramref name="hand"/> grips in
    /// <paramref name="rest"/> (its matrix without that turn, the palm at <paramref name="grip"/>) ends up at
    /// <paramref name="raisedGrip"/> (<see cref="GuardGrip"/>). A display rotation alone turns the sprite about its own
    /// center, which would swing a sword's grip out of the fist.
    /// </summary>
    internal static Matrix4x4 Turned(in Matrix4x4 rest, in Matrix4x4 turned, in Matrix4x4 hand, Vector3 grip,
        Vector3 raisedGrip)
    {
        if (!Matrix4x4.Invert(rest, out var toItem)) return turned;
        var gripped = Vector3.Transform(Vector3.Transform(grip, hand), toItem);
        return turned * Matrix4x4.CreateTranslation(Vector3.Transform(raisedGrip, hand) - Vector3.Transform(gripped, turned));
    }

    /// <summary>
    /// Where the gripped spot of the item in <paramref name="player"/>'s main hand (the left one when
    /// <paramref name="offhand"/>) sits as its guard comes up, from the resting <paramref name="grip"/>: at rest the
    /// item is lifted just clear of the forearm, which reads as held while the arm hangs or carries, but with the
    /// forearm level in the sword guard it would leave the hilt floating above the fist, so the sword's grip sinks into
    /// the fist itself (<see cref="SwordGuardGrip"/>). A shield stays where it is strapped.
    /// </summary>
    internal static Vector3 GuardGrip(PlayerModel player, bool offhand, Vector3 grip) =>
        offhand || player.GuardOffhand ? grip : Vector3.Lerp(grip, SwordGuardGrip, player.GuardBlend);

    /// <summary>The gripped spot of a sword held in the guard, in the hand anchor's frame: inside the fist.</summary>
    internal static readonly Vector3 SwordGuardGrip = new(0f, 0f, 0f);

    /// <summary>
    /// Where a wound-up item is moved to in first person, for a palm at <paramref name="palmFromEye"/> and the unit
    /// <paramref name="aim"/>: the cocked hand is beside and behind the eye, where a level javelin would sit wholly out
    /// of view, so it is slid <see cref="AimedFirstPersonReach"/> along the aim and pulled
    /// <see cref="AimedFirstPersonPull"/> of the way onto the line of sight, bringing its front half into the frame.
    /// Scaled by the first-person body's back shift (<paramref name="backOffset"/>), so it is zero from the shoulder
    /// camera and for a remote player, and fades with the glide between the two views.
    /// </summary>
    internal static Vector3 FirstPersonAimShift(Vector3 palmFromEye, Vector3 aim, float backOffset)
    {
        var firstPerson = MathUtils.Clamp01(backOffset / PlayerModel.FirstPersonBodyBack);
        var offAxis = palmFromEye - aim * Vector3.Dot(palmFromEye, aim);
        return (aim * AimedFirstPersonReach - offAxis * AimedFirstPersonPull) * firstPerson;
    }

    /// <summary>Blocks a wound-up item is slid along the aim in first person (<see cref="FirstPersonAimShift"/>).</summary>
    internal const float AimedFirstPersonReach = 0.45f;

    /// <summary>The share of its distance from the line of sight a wound-up item is pulled in by in first person.</summary>
    internal const float AimedFirstPersonPull = 0.45f;

    /// <summary>
    /// A point-first throwable (<see cref="Item.ThrowAligned"/>) wound up for a throw: <paramref name="held"/>,
    /// its resting matrix, turned by <paramref name="weight"/> (0 at rest, 1 fully cocked) to lie along
    /// <paramref name="aim"/>, the thrower's view, tip first, exactly as it will fly
    /// (<see cref="ThrownProjectile.AlignedRotation"/>), turning about the palm of <paramref name="hand"/>: the
    /// spot of the item the hand grips at rest (where its <c>display</c> puts the palm) stays in the palm.
    /// So a javelin is carried level over the shoulder and leaves the hand already pointing where it goes,
    /// whatever the arm is doing. <paramref name="scale"/> is the item's drawn size in the hand, and
    /// <paramref name="shift"/> moves it that far at full weight (<see cref="FirstPersonAimShift"/>).
    /// </summary>
    internal static Matrix4x4 Aimed(in Matrix4x4 held, in Matrix4x4 hand, float weight, Vector3 aim, float scale,
        Vector3 grip, Vector3 shift = default)
    {
        if (weight <= 0f || !Matrix4x4.Decompose(held, out _, out var rest, out _)
                         || !Matrix4x4.Invert(held, out var toItem)) return held;

        var palm = Vector3.Transform(grip, hand);
        var gripped = Vector3.Transform(palm, toItem);
        var aimed = Quaternion.CreateFromRotationMatrix(ThrownProjectile.AlignedRotation(aim));
        var turned = Matrix4x4.CreateScale(scale)
                     * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rest, aimed, weight));
        return turned * Matrix4x4.CreateTranslation(palm - Vector3.Transform(gripped, turned) + shift * weight);
    }

    /// <summary>A lantern hangs upright below the hand's grip, regardless of the wrist's rotation. The left hand
    /// (<paramref name="offhand"/>) mirrors the grip and the tilt so the lantern hangs inward of that arm too.</summary>
    internal static Matrix4x4 LanternMatrix(Matrix4x4 hand, float yawDeg, float scale = HeldBlockScale, bool offhand = false)
    {
        var side = offhand ? -1f : 1f;
        var grip = Vector3.Transform(new Vector3(-0.06f * side, 0.02f, -0.10f), hand);
        // Pivot at the chain's top. A small outward tilt clears the forearm while the grip stays in the fingers.
        return Matrix4x4.CreateTranslation(0f, -.5f, 0f) * Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateRotationZ(LanternConfig.HangTilt * side)
            * Matrix4x4.CreateRotationY(-MathUtils.ToRadians(yawDeg + 90f)) * Matrix4x4.CreateTranslation(grip);
    }

    /// <summary>The matrix of a bucket (its block model, centered on the origin) in <paramref name="hand"/>: upright below
    /// the fist that grips its bail, whatever the wrist does, turned with the body. In first person it would hang out of
    /// view behind that fist, so there it is held up beside it (<see cref="BucketViewShift"/>).</summary>
    internal static Matrix4x4 BailMatrix(Matrix4x4 hand, float yawDeg, float pitchDeg, float backOffset, bool offhand)
    {
        var side = offhand ? -1f : 1f;
        var aim = Vector3Utils.FromYawPitch(yawDeg, pitchDeg);
        var (right, up) = BowString.ViewAxes(aim);
        var firstPerson = MathUtils.Clamp01(backOffset / PlayerModel.FirstPersonBodyBack);
        var shift = (right * (BucketViewShift.X * side) + up * BucketViewShift.Y + aim * BucketViewShift.Z) * firstPerson;
        return Matrix4x4.CreateTranslation(0f, -BailHeight, 0f) * Matrix4x4.CreateScale(HeldBucketScale)
            * Matrix4x4.CreateRotationY(-MathUtils.ToRadians(yawDeg + 90f))
            * Matrix4x4.CreateTranslation(shift + Vector3.Transform(new Vector3(BailGrip.X * side, BailGrip.Y, BailGrip.Z), hand));
    }

    /// <summary>
    /// The model matrix a held block's cube is drawn with in <paramref name="hand"/>: a lantern hangs from the grip
    /// (<see cref="LanternMatrix"/>), anything else sits in the palm at <see cref="BlockScale"/>. The one definition
    /// the local and the remote players' held blocks share.
    /// </summary>
    internal static Matrix4x4 BlockMatrix(Matrix4x4 hand, BlockType block, float yawDeg, bool offhand) =>
        block.Lantern ? LanternMatrix(hand, yawDeg, offhand: offhand)
            : Pose(hand, Matrix4x4.Identity, HeldBlockScale * BlockSizeFactor(block), HeldBlockGrip);

    /// <summary>
    /// What a held block's scale is multiplied by. The shared cube of a two-cell block (a door, a waystone) is both
    /// halves fitted to one cell (<c>BlockCubeCache.WholeModel</c>), which suits an icon or a drop; in the hand it is
    /// scaled back up (2) so it stands twice as tall as a held one-cell block, its actual size beside them.
    /// </summary>
    internal static float BlockSizeFactor(BlockType block) => block.UpperHalfId != 0 || block.SideHalfId != 0 ? 2f : 1f;

    /// <summary>The first-person body's back shift at a shoulder-camera blend (0 first person, 1 shoulder).</summary>
    internal static float BackOffset(float shoulderBlend) => PlayerModel.FirstPersonBodyBack * (1f - shoulderBlend);
}
