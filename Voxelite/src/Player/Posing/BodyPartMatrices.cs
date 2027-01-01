using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>The world matrices of the body parts (torso frame, head, two-segment arms riding the torso with their socket and pull, legs off the root) and the held item's hand anchor.</summary>
internal sealed class BodyPartMatrices
{
    private readonly PlayerModel _model;

    internal BodyPartMatrices(PlayerModel model) => _model = model;

    private const float PelvisFallback = 0.75f;
    // How far the head bows (radians) to the arm being wrapped
    private const float WrapNod = 0.10f;

    // The mods the body is drawn with. A bow's draw turns the body side-on, the left shoulder (the bow's) leading, while
    // the head keeps looking down the arrow
    private PoseMods BodyMods()
    {
        var mods = _model.Secondary.ComputeMods();
        var bow = _model.Bow;
        if (bow.BodyWeight() <= 0f) return mods;
        var hips = -bow.RootTwist();
        var waist = -bow.TorsoTwist();
        return mods with { RootYaw = mods.RootYaw + hips, TorsoYaw = mods.TorsoYaw + waist, HeadYaw = mods.HeadYaw - hips - waist };
    }

    // The legs turn back against the body's twist so the feet stay planted
    private static float LegYaw(in PoseMods mods) => -mods.RootYaw * SliceMotion.SliceLegCounter;

    /// <summary>How far the pose's forward lean (the flight's torso, the swim's body tilt) swings the head and the shoulders
    /// ahead of the hips: what the first-person body is set back by, so looking down never lands on the neck from behind.</summary>
    internal float LeanSetback() => LeanSetback(_model.GetPose(0f), _model.Secondary.ComputeMods());

    private float LeanSetback(in PlayerModel.Pose pose, in PoseMods mods)
    {
        var hipY = _model.Rig.Parts.TryGetValue("ThighL", out var hip) ? hip.Pivot.Y : PelvisFallback;
        var lean = MathF.Max(0f, MathF.Sin(-pose.TorsoPitch)) + MathF.Max(0f, MathF.Sin(-mods.SwimPitch));
        return lean * MathF.Max(0f, Camera.EyeHeight - hipY);
    }

    /// <summary>The body of <see cref="PlayerModel.GetSkirtDrape"/>.</summary>
    internal SkirtDrape GetSkirtDrape(float pitchDeg) => SkirtDrape.Over(_model.GetPose(pitchDeg), _model.Ride.LegSpread,
        LegYaw(BodyMods()), _model.Ride.Blend, -_model.AirVelocity * _model.AirBlend, _model.Ride.LegSplay);

    /// <summary>The body of <see cref="PlayerModel.GetPartMatrix"/>.</summary>
    internal Matrix4x4 GetPartMatrix(string part, Vector3 eyePos, float yawDeg, float pitchDeg, float backOffset = 0f)
    {
        var pose = _model.GetPose(pitchDeg);
        var pitchRad = MathUtils.ToRadians(pitchDeg);
        var rig = _model.Rig;
        Vector3 Pivot(string name) => rig.Parts[name].Pivot;
        // A rider sways with its mount's seat
        var feet = eyePos - new Vector3(0f, Camera.EyeHeight, 0f) + _model.Ride.Sway * _model.Ride.Blend;
        // Where the feet really are: the shift back below moves the drawn body, never a ledge's edge the hands hold
        var trueFeet = feet;
        // A body mod is applied on top of the torso lean: the swim tips the whole body forward about the hips.
        var mods = BodyMods();
        var bow = _model.Bow;
        // A drawn bow tips the first-person body about the eye with the look, all of it (no effect from outside)
        var bowTip = Matrix4x4.CreateTranslation(-eyePos)
            * Matrix4x4.CreateFromAxisAngle(BowString.ViewAxes(Vector3Utils.FromYawPitch(yawDeg, 0f)).Right,
                bow.FirstPersonTip(backOffset, pitchDeg))
            * Matrix4x4.CreateTranslation(eyePos);
        if (backOffset != 0f)
        {
            // By the share of the first-person shift there is, so the body does not jump on the way to the shoulder view
            backOffset += LeanSetback(pose, mods) * MathUtils.Clamp01(backOffset / PlayerModel.FirstPersonBodyBack);
            var yawBase = yawDeg * MathF.PI / 180f;
            feet -= new Vector3(MathF.Cos(yawBase) * backOffset, 0f, MathF.Sin(yawBase) * backOffset);
        }
        // Model faces -Z at rest; this yaw maps it onto the camera's horizontal facing
        // (at the default -90 it is the identity, verified against Camera.GetForwardVector).
        // A lagging body faces its own yaw and the head makes up the difference.
        // The blade swing in progress (a slice or a sword swing), or every term zero
        var blade = _model.Blade;
        var bodyYawDeg = _model.DrawnBodyYaw(yawDeg);
        var yawRad = -(bodyYawDeg + 90f) * MathF.PI / 180f;
        // Swimming tips the body forward about the hips, a death lays it over about the feet.
        var pelvisY = rig.Parts.TryGetValue("ThighL", out var thigh) ? thigh.Pivot.Y : PelvisFallback;
        var local = Matrix4x4.Identity;
        if (mods.SwimPitch != 0f || mods.SwimRoll != 0f)
            local = Matrix4x4.CreateTranslation(0f, -pelvisY, 0f) * Matrix4x4.CreateRotationX(mods.SwimPitch)
                    * Matrix4x4.CreateRotationZ(mods.SwimRoll) * Matrix4x4.CreateTranslation(0f, pelvisY, 0f);
        if (mods.DeathPitch != 0f)
            local *= Matrix4x4.CreateRotationX(mods.DeathPitch);
        // A dodge's slide leans the whole body over about its feet
        if (_model.IsDodging && _model.DodgeLeans)
            local *= DodgeMotion.BodyLean(_model.DodgeProgress, _model.DodgeDirection);
        var root = local * Matrix4x4.CreateRotationY(yawRad + mods.RootYaw) * Matrix4x4.CreateTranslation(feet + new Vector3(0f, pose.Bob, 0f))
            * bowTip;
        // Sitting flat on a mount the whole body tips with it about the hips
        if (_model.Ride.Tilt is { IsIdentity: false } tilt)
        {
            var hips = feet + new Vector3(0f, pelvisY + pose.Bob, 0f);
            root *= Matrix4x4.CreateTranslation(-hips) * Matrix4x4.CreateFromQuaternion(tilt) * Matrix4x4.CreateTranslation(hips);
        }
        var swingAxis = Vector3.UnitX;

        // The torso frame: hip-origin, so it turns about the hips. The neck and both shoulders are its
        // children (their pivots are expressed relative to the hips), so whatever the torso does - lean,
        // twist, roll - they ride on it and can never come off it or sink into it.
        var torsoFrame = Matrix4x4.CreateFromAxisAngle(swingAxis, pose.TorsoPitch)
                         * Matrix4x4.CreateRotationY(mods.TorsoYaw) * Matrix4x4.CreateRotationZ(mods.TorsoRoll)
                         * Matrix4x4.CreateTranslation(Pivot("Torso")) * root;

        Matrix4x4 Torso() => torsoFrame;

        // On a ledge the head only tilts toward the look, and stays level while the torso leans over the edge
        var ledgeBlend = _model.Ledge.Blend;
        var headPitch = MathUtils.Lerp(MathUtils.ToRadians(pitchDeg) * 0.8f, LedgePose.HeadTiltPitch(pitchDeg), ledgeBlend);
        // nod: how far the head bows to what the hands do (a bite, the arm being wrapped)
        Matrix4x4 HeadOnTorso(float nod) =>
            Matrix4x4.CreateFromAxisAngle(swingAxis, headPitch + mods.HeadPitch - nod)
            * Matrix4x4.CreateRotationY(mods.HeadYaw)
            * Matrix4x4.CreateFromAxisAngle(swingAxis, -pose.TorsoPitch * ledgeBlend)
            * Matrix4x4.CreateTranslation(Pivot("Head") - Pivot("Torso"));
        Matrix4x4 HeadFrame(float nod) => HeadOnTorso(nod) * torsoFrame;
        var headNod = _model.Eating.Nod + WrapNod * _model.Wrap.Weight;
        Matrix4x4 Head() => HeadFrame(headNod);
        Matrix4x4 Beard() =>
            Matrix4x4.CreateFromAxisAngle(swingAxis, BeardPose.Swing(headPitch + mods.HeadPitch - headNod, mods.HeadYaw, _model.TorsoShape.ChestDepth))
            * Matrix4x4.CreateTranslation(BeardPose.Hinge - Pivot("Head")) * Head();

        // The arm's two frames: the base flexion and yaw, then the pose-specific overlays.
        void ArmFrames(Vector3 pivot, float shoulder, float sweep, float elbow,
            out Quaternion upper, out Quaternion fore)
        {
            // Drift the hands toward the view center so they read at the bottom of the
            // frame instead of out at the edges. Right arm (+X) yaws one way, left the other.
            // The slice sweep rides that same yaw but is applied after the forward pitch
            // (System.Numerics is row-vector, so the leftmost factor runs first), carrying the
            // raised arm through a horizontal arc instead of twisting a hanging one.
            var side = pivot.X > 0f ? 1f : -1f;
            upper = LimbFrames.FrameOf(Matrix4x4.CreateFromAxisAngle(swingAxis, shoulder)
                            * Matrix4x4.CreateFromAxisAngle(Vector3.UnitY, side * PlayerModel.ArmInwardYaw + sweep + _model.SwayYaw));
            fore = LimbFrames.FrameOf(Matrix4x4.CreateFromAxisAngle(swingAxis, elbow));
            _model.Overlays.ApplyArmFrames(side, ref upper, ref fore);
            BowArm(pivot, side, ref upper, ref fore);
            PourArm(pivot, side, ref upper, ref fore);
            GrappleReach(pivot, side, ref upper, ref fore);
            TapReach(pivot, side, ref upper, ref fore);
            if (side > 0f && _model.Eating.Weight > 0f && Matrix4x4.Invert(torsoFrame, out var toTorso))
            {
                var target = Vector3.Transform(_model.Eating.HandTarget(backOffset, _model.ArmsSwapped), Head() * toTorso);
                if (_model.ArmsSwapped) target.X = -target.X;
                ArmSolver.BlendReach(pivot - Pivot("Torso") + _model.ShoulderPull(true), -Vector3.UnitX,
                    target, new Vector3(0.7f, -1f, -0.2f), _model.HandDepth(), _model.Eating.Weight, ref upper, ref fore);
            }
            WrapArm(side, ref upper, ref fore);
            LedgeArm(pivot, side, ref upper, ref fore);
            GlideArm(pivot, side, ref upper, ref fore);
            BookArm(pivot, side, ref upper, ref fore);
            // The arm now hangs off the torso, so the torso's twist turns it too. The authored poses (a blade
            // swing's sweep, the cocked throw, the cast, the punch) were tuned in body space, so while one is showing the twist
            // is taken back out of the arm's yaw and its hand path stays where it was; an idle arm simply follows
            // the torso round.
            var authored = side > 0f ? MathUtils.Clamp01(MathF.Max(MathF.Max(blade.Stroke, CastMotion.Weight(_model.CastProgress, _model.ChannelHold)),
                MathF.Max(_model.ThrowArm.ThrowArmWeight(), _model.Jab.PunchActivity()))) : 0f;
            var slotTwist = _model.ArmsSwapped ? -mods.TorsoYaw : mods.TorsoYaw;
            if (authored > 0f && slotTwist != 0f)
                upper = LimbFrames.FrameOf(Matrix4x4.CreateFromQuaternion(upper) * Matrix4x4.CreateRotationY(-slotTwist * authored));
            // The bow's hands stay on the arrow's line: that hold keeps clear by its elbow (BowPose.ApplyArm)
            ChestClearance.Apply(_model.TorsoShape, pivot - Pivot("Torso") + _model.ShoulderPull(side > 0f),
                Pivot(side > 0f ? "ForearmR" : "ForearmL") - pivot, fore, _model.HandDepth(), _model.ForearmHalfWidth(),
                1f - bow.BodyWeight(), ref upper);
        }

        // A bow's hold: the slot's fist is put on its place on the arrow's line, worked out in the world and brought
        // into the torso's space (the slots' own, mirrored while the left arm acts). The left arm is always the bow's
        // and the right the string's, so the bow arm is the left slot, or the right one while the slots are mirrored
        void BowArm(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            if (bow.BodyWeight() <= 0.001f || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var aim = Vector3Utils.FromYawPitch(yawDeg, pitchDeg);
            var headEye = Vector3.Transform(feet + new Vector3(0f, Camera.EyeHeight + pose.Bob, 0f), bowTip);
            var hands = bow.Hands(headEye, aim);
            var mirrored = _model.ArmsSwapped;
            var mirror = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
            Vector3 Point(Vector3 world) => Vector3.Transform(world, toTorso) * mirror;
            Vector3 Axis(Vector3 world) => Vector3.TransformNormal(world, toTorso) * mirror;
            var (viewRight, viewUp) = BowString.ViewAxes(aim);
            var bowArm = side > 0f == mirrored;
            var shoulder = pivot - Pivot("Torso") + _model.ShoulderPull(side > 0f);
            bow.ApplyArm(bowArm ? 1f : -1f, shoulder, new Vector3(-side, 0f, 0f),
                Point(bowArm ? hands.BowHand : hands.StringHand), Axis(-viewRight), Axis(viewUp), Axis(aim),
                _model.HandDepth(), ref upper, ref fore);
        }

        // A pour's reach: the right fist is put on its hold point over the mold (PourPose.HandTarget), worked out in the
        // world from the shoulder and brought into the torso's space like the bow's. The crucible is the main hand's,
        // so only the right arm reaches, and not while the arms are swapped for an offhand action.
        void PourArm(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            if (side <= 0f || _model.ArmsSwapped || _model.Pour.Lower() <= 0.001f
                || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var shoulder = pivot - Pivot("Torso") + _model.ShoulderPull(true);
            var hand = PourPose.HandTarget(Vector3.Transform(shoulder, torsoFrame), _model.PourTarget,
                PlayerRig.UpperArmLength - _model.HandDepth());
            _model.Pour.ApplyArm(shoulder, Vector3.Transform(hand, toTorso), _model.HandDepth(), ref upper, ref fore);
        }

        // A grappling hook's rope: the left fist reaches along it toward the hook (ReachPose.HandTarget), worked out in
        // the world from the shoulder and brought into the torso's space like the pour's; the right hand keeps its hold
        void GrappleReach(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            var grapple = _model.GrappleArm;
            if (side >= 0f || _model.ArmsSwapped || grapple.Weight <= 0.001f
                || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var shoulder = pivot - Pivot("Torso") + _model.ShoulderPull(false);
            var hand = ReachPose.HandTarget(Vector3.Transform(shoulder, torsoFrame), grapple.Target,
                PlayerRig.UpperArmLength - _model.HandDepth());
            var (solvedUpper, solvedFore) = ArmSolver.Reach(Vector3.Transform(hand, toTorso) - shoulder,
                new Vector3(-0.6f, -1f, 0.3f), -_model.HandDepth());
            var weight = MathUtils.SmoothStep(grapple.Weight);
            LimbFrames.Blend(ref upper, solvedUpper, weight);
            LimbFrames.Blend(ref fore, solvedFore, weight);
        }

        // A bandage's winding: the free slot's fist is put across the body before the head and the acting slot's goes
        // round that forearm (WrapPose), in the torso's space; the head's frame without its nod, so the arms do not
        // chase the head they bow
        void WrapArm(float side, ref Quaternion upper, ref Quaternion fore)
        {
            var wrap = _model.Wrap;
            if (wrap.Weight <= 0.001f || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            Vector3 Shoulder(bool right) =>
                Pivot(right ? "UpperArmR" : "UpperArmL") - Pivot("Torso") + _model.ShoulderPull(right);
            wrap.ApplyArm(side, HeadFrame(0f) * toTorso, _model.ArmsSwapped, Shoulder(false), Shoulder(true), backOffset,
                _model.HandDepth(), _model.ForearmHalfWidth(), ref upper, ref fore);
        }

        // A sap extractor held to a tap hole: the right fist reaches the tool's spout onto the bark (ReachPose.HandTarget),
        // worked out in the world like the pour's; the extractor is the main hand's, so not while the arms are swapped
        void TapReach(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            var tap = _model.TapArm;
            if (side <= 0f || _model.ArmsSwapped || tap.Weight <= 0.001f
                || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var shoulder = pivot - Pivot("Torso") + _model.ShoulderPull(true);
            var hand = ReachPose.HandTarget(Vector3.Transform(shoulder, torsoFrame), tap.Target,
                PlayerRig.UpperArmLength - _model.HandDepth());
            var (solvedUpper, solvedFore) = ArmSolver.Reach(Vector3.Transform(hand, toTorso) - shoulder,
                new Vector3(0.6f, -1f, 0.3f), -_model.HandDepth());
            var weight = MathUtils.SmoothStep(tap.Weight);
            LimbFrames.Blend(ref upper, solvedUpper, weight);
            LimbFrames.Blend(ref fore, solvedFore, weight);
        }

        // A ledge's hold: both fists are put on the edge (LedgePose.HandOnEdge, in the body's own space), worked out in the
        // world and brought into the torso's space like the bow's, the elbows down along the wall and a little out
        void LedgeArm(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            var ledge = _model.Ledge;
            if (ledge.Holds)
                HoldArm(pivot, side, ledge.HandOnEdge(side), new Vector3(side * 0.35f, -1f, 0.15f), ledge.Blend, ref upper, ref fore);
        }

        // A glider's hold: both fists overhead on its grips (GlidePose.HandAt), the elbows out to the sides
        void GlideArm(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            var glide = _model.Glide;
            if (glide.IsShown)
                HoldArm(pivot, side, glide.HandAt(side), new Vector3(side, -0.4f, 0.2f), MathUtils.SmoothStep(glide.Blend),
                    ref upper, ref fore);
        }

        // Puts the slot's fist on a point of the body's own space, its elbow toward the hint
        void HoldArm(Vector3 pivot, float side, Vector3 at, Vector3 elbow, float weight, ref Quaternion upper,
            ref Quaternion fore)
        {
            if (!Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var mirror = new Vector3(_model.ArmsSwapped ? -1f : 1f, 1f, 1f);
            var shoulder = pivot - Pivot("Torso") + _model.ShoulderPull(side > 0f);
            var hand = Vector3.Transform(Vector3.Transform(at, root) + trueFeet - feet, toTorso) * mirror;
            var (solvedUpper, solvedFore) = ArmSolver.Reach(hand - shoulder, elbow, -_model.HandDepth());
            LimbFrames.Blend(ref upper, solvedUpper, weight);
            LimbFrames.Blend(ref fore, solvedFore, weight);
        }

        // The open book's hold: the hand that carries it is put under its spine (BookPose.PalmPoint), worked out in the
        // world from the book's place before the eye and brought into the torso's space like the bow's. The right arm is
        // the left slot while the slots are mirrored; the other arm is free
        void BookArm(Vector3 pivot, float side, ref Quaternion upper, ref Quaternion fore)
        {
            var book = _model.Book;
            var mirrored = _model.ArmsSwapped;
            var leftArm = side > 0f == mirrored;
            if (leftArm != book.InLeftHand || book.Held <= 0.001f || !Matrix4x4.Invert(torsoFrame, out var toTorso)) return;
            var mirror = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
            var world = Vector3.Transform(BookPose.PalmPoint, book.Frame(eyePos, yawDeg, pitchDeg));
            ArmSolver.BlendReach(pivot - Pivot("Torso") + _model.ShoulderPull(side > 0f), new Vector3(-side, 0f, 0f),
                Vector3.Transform(world, toTorso) * mirror, new Vector3(side * 0.6f, -1f, 0.35f), _model.HandDepth(),
                MathUtils.SmoothStep(book.Held), ref upper, ref fore);
        }

        // A shoulder sits where it rests on the torso, slid in toward the body as the arm lifts (the socket), plus its
        // pull toward the reaching arm, in the torso frame.
        Matrix4x4 UpperArm(Vector3 pivot, Quaternion upper) =>
            Matrix4x4.CreateFromQuaternion(upper)
            * Matrix4x4.CreateTranslation(pivot - Pivot("Torso") + _model.ShoulderPull(pivot.X > 0f)
                + new Vector3(pivot.X > 0f ? -1f : 1f, 0f, 0f) * LimbFrames.ShoulderSocketInward * LimbFrames.SocketWeight(upper)) * torsoFrame;

        // The legs turn out to the sides astride a mount
        Matrix4x4 Thigh(Vector3 pivot, float hip) =>
            Matrix4x4.CreateFromAxisAngle(swingAxis, hip)
            * Matrix4x4.CreateRotationZ(MathF.Sign(pivot.X) * _model.Ride.LegSpread)
            * Matrix4x4.CreateRotationY(-MathF.Sign(pivot.X) * _model.Ride.LegSplay)
            * Matrix4x4.CreateRotationY(LegYaw(mods))
            * Matrix4x4.CreateTranslation(pivot) * root;

        // The jab swings the arm across to the aim's own side as it extends, and back out on the
        // recovery. PunchArmYaw is absolute while UpperArm adds ArmInwardYaw on its own, so that
        // fixed term is taken back out here.
        var rightArmYaw = blade.ArmYaw + _model.Jab.PunchArmYaw(pitchRad, pose.TorsoPitch) - PlayerModel.ArmInwardYaw;
        // Through a blade swing the arm is eased from the carrying pose into the swing's own (the slice's
        // extended arm, the sword's raised or dropped one) by the stroke.
        var rightShoulder = MathUtils.Lerp(pose.RightShoulder, blade.Shoulder, blade.Stroke);
        var rightElbow = MathUtils.Lerp(pose.RightElbow, blade.Elbow, blade.Stroke);

        // Lowering the hand by translating the arm would detach the shoulder from the torso
        // (only visible in third person), so instead keep the shoulder fixed and re-solve the
        // shoulder pitch and elbow that land the hand at the same lowered spot.
        if (blade.HandLift != 0f)
        {
            ArmSolver.ArmHandOffset(rightShoulder, rightElbow, out var handY, out var handZ);
            (rightShoulder, rightElbow) = ArmSolver.SolveArm(handY + blade.HandLift, handZ);
        }

        // Child joints ride their parent: the elbow offset is the file's forearm pivot minus
        // its upper-arm pivot, so reshaped limbs keep working.
        Matrix4x4 Arm(bool right, bool forearm)
        {
            var upperPivot = Pivot(right ? "UpperArmR" : "UpperArmL");
            Quaternion upper, fore;
            if (right)
                ArmFrames(upperPivot, rightShoulder, rightArmYaw, rightElbow, out upper, out fore);
            else
                ArmFrames(upperPivot, pose.LeftShoulder, 0f, pose.LeftElbow, out upper, out fore);
            return forearm
                ? Matrix4x4.CreateFromQuaternion(fore)
                  * Matrix4x4.CreateTranslation(Pivot(right ? "ForearmR" : "ForearmL") - upperPivot)
                  * UpperArm(upperPivot, upper)
                : UpperArm(upperPivot, upper);
        }

        // While the left arm acts, the pose's right slot is the acting arm: each arm is the other slot's, mirrored
        // across the torso (about the torso frame, so the shoulder stays on the torso through its twist).
        Matrix4x4 Mirrored(Matrix4x4 slotArm)
        {
            Matrix4x4.Invert(torsoFrame, out var inverse);
            var flip = Matrix4x4.CreateScale(-1f, 1f, 1f);
            return flip * (slotArm * inverse) * flip * torsoFrame;
        }

        var swapped = _model.ArmsSwapped;
        Matrix4x4 ArmPart(bool right, bool forearm) => swapped
            ? Mirrored(Arm(!right, forearm))
            : Arm(right, forearm);

        return part switch
        {
            "Torso" => Torso(),
            "Head" => Head(),
            "Beard" => Beard(),
            "UpperArmL" => ArmPart(false, false),
            "UpperArmR" => ArmPart(true, false),
            "ForearmL" => ArmPart(false, true),
            "ForearmR" => ArmPart(true, true),
            "ThighL" => Thigh(Pivot("ThighL"), pose.LeftHip),
            "ThighR" => Thigh(Pivot("ThighR"), pose.RightHip),
            "ShinL" => Matrix4x4.CreateFromAxisAngle(swingAxis, pose.LeftKnee)
                * Matrix4x4.CreateTranslation(Pivot("ShinL") - Pivot("ThighL"))
                * Thigh(Pivot("ThighL"), pose.LeftHip),
            "ShinR" => Matrix4x4.CreateFromAxisAngle(swingAxis, pose.RightKnee)
                * Matrix4x4.CreateTranslation(Pivot("ShinR") - Pivot("ThighR"))
                * Thigh(Pivot("ThighR"), pose.RightHip),
            // The cloth is laid over the legs in the hips' own space (SkirtDrape)
            SkirtDrape.Part => Matrix4x4.CreateTranslation(Pivot("Torso")) * root,
            _ when HairSwing.Drives(part) => _model.Hair.PartMatrix(part, HeadOnTorso(headNod), Pivot("Head")) * torsoFrame,
            _ => Matrix4x4.Identity,
        };
    }

    /// <summary>The body of <see cref="PlayerModel.GetOffhandAnchorMatrix"/>: the left fist, oriented in body space.</summary>
    internal Matrix4x4 GetOffhandAnchorMatrix(Vector3 eyePos, float yawDeg, float backOffset = 0f, float pitchDeg = 0f)
    {
        var forearm = GetPartMatrix("ForearmL", eyePos, yawDeg, pitchDeg, backOffset);
        var fist = Vector3.Transform(new Vector3(0f, _model.HandDepth(), 0f), forearm);
        var yawRad = -(_model.DrawnBodyYaw(yawDeg) + 90f) * MathF.PI / 180f;
        if (!_model.ArmsSwapped)
            return Anchor(Matrix4x4.CreateRotationY(yawRad + _model.SwayYaw), yawRad, fist);

        // The left hand is the one acting: the right hand's aim-following rotation, mirrored across the body
        var pitchRad = MathUtils.ToRadians(pitchDeg);
        var punchYaw = _model.Jab.PunchArmYaw(pitchRad, _model.GetPose(pitchDeg).TorsoPitch) + _model.SwayYaw;
        return Anchor(Matrix4x4.CreateRotationX(pitchRad * _model.Jab.PunchActivity())
               * Matrix4x4.CreateRotationY(yawRad - punchYaw), yawRad, fist);
    }

    // A hand anchor: the body-space orientation at the fist. A dodge's slide leans the body over, so the orientation
    // leans with it (the lean, carried from the body's space into the world's by its yaw).
    private Matrix4x4 Anchor(Matrix4x4 rotation, float yawRad, Vector3 fist)
    {
        if (_model.IsDodging && _model.DodgeLeans)
            rotation = rotation * Matrix4x4.CreateRotationY(-yawRad)
                       * DodgeMotion.BodyLean(_model.DodgeProgress, _model.DodgeDirection) * Matrix4x4.CreateRotationY(yawRad);
        return rotation * Matrix4x4.CreateTranslation(fist);
    }

    /// <summary>The body of <see cref="PlayerModel.GetHandAnchorMatrix"/>.</summary>
    internal Matrix4x4 GetHandAnchorMatrix(Vector3 eyePos, float yawDeg, float backOffset = 0f, float pitchDeg = 0f)
    {
        var forearm = GetPartMatrix("ForearmR", eyePos, yawDeg, pitchDeg, backOffset);
        var fist = Vector3.Transform(new Vector3(0f, _model.HandDepth(), 0f), forearm);
        var yawRad = -(_model.DrawnBodyYaw(yawDeg) + 90f) * MathF.PI / 180f;
        var pitchRad = MathUtils.ToRadians(pitchDeg);
        // The jab is thrown along the aim rather than the body, so the tool takes the look pitch
        // and the jab's swing for the length of the swing, then drops both as the arm settles.
        // (the left hand takes the jab while the arms are swapped, and the right hand just carries)
        if (_model.ArmsSwapped)
            return Anchor(Matrix4x4.CreateRotationY(yawRad + _model.SwayYaw), yawRad, fist);
        var punch = _model.Jab.PunchActivity();
        var rotation = Matrix4x4.CreateRotationX(pitchRad * punch)
                       * Matrix4x4.CreateRotationY(yawRad + _model.Jab.PunchArmYaw(pitchRad, _model.GetPose(pitchDeg).TorsoPitch) + _model.SwayYaw);

        // A blade swing carries the blade by the wrist: its tip points along the forearm (the item's tip is its local +Y,
        // the forearm's hand end its local -Y), cocked up a little and rolled about its length, and it takes over from
        // the body-space orientation as the stroke ramps in, so the blade follows the hand's sweep instead of a
        // separate formula and never turns up in the middle of the cut.
        var blade = _model.Blade;
        if (blade.Stroke > 0f)
        {
            var forearmRotation = forearm;
            forearmRotation.Translation = Vector3.Zero;
            var wrist = Matrix4x4.CreateRotationX(MathF.PI) * Matrix4x4.CreateRotationY(blade.BladeRoll)
                        * Matrix4x4.CreateRotationX(blade.BladeCant) * forearmRotation
                        * Matrix4x4.CreateRotationY(blade.BladeYaw);
            rotation = Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(LimbFrames.FrameOf(rotation), LimbFrames.FrameOf(wrist), blade.Stroke));
        }

        return Anchor(rotation, yawRad, fist);
    }
}
