using System;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Whips;

namespace VoxelEngine.Player;

/// <summary>
/// Blocky Minecraft-like player model with two-segment limbs: upper arm + forearm and
/// thigh + shin instead of Minecraft's single-piece limbs. The shape (part pivots, cubes,
/// skin) comes from a <see cref="PlayerRig"/> — loaded from the Blockbench project at
/// assets/models/player/player.bbmodel when present, built-in Steve otherwise — while the
/// posing itself stays procedural below. The model faces -Z at yaw -90, i.e. the same
/// direction the camera looks at spawn.
/// </summary>
public class PlayerModel
{

    public const float MineDuration = 0.25f;

    // Slice attack (items with AttackPattern.Slice). One swing lasts SliceDuration and is a
    // wind-up, a strike and a recovery, all eased so the pose equals the idle hold at both ends
    // (no snap). The strike sweeps the raised right arm from the wind-up side through the aim to
    // the far side, while the blade rolls from upright to horizontal-outward.
    // SliceImpactProgress is where the sweep crosses the aim, which is also where the swing's
    // damage lands.
    public const float SliceDuration = 0.7f;

    /// <summary>Progress through a slice swing at which it crosses the aim and the damage lands.</summary>
    public const float SliceImpactProgress = 0.375f;

    // Sword attack (items with AttackPattern.Sword): the cut, back cut and chop chain. Each swing has its
    // own length and impact (SwordMotion), and like the slice is a wind-up, a strike and a recovery
    // that equal the idle hold at both ends.

    /// <summary>Seconds one sword swing of <paramref name="swing"/> lasts.</summary>
    public static float SwordDuration(SwordSwing swing) => SwordMotion.Duration(swing);

    /// <summary>Progress through <paramref name="swing"/> at which its damage lands.</summary>
    public static float SwordImpactProgress(SwordSwing swing) => SwordMotion.ImpactProgress(swing);

    /// <summary>Progress through a heavy blow where the raised blade holds while it charges.</summary>
    public static float SwordChargeHoldProgress => SwordMotion.ChargeHoldProgress(SwordSwing.Heavy);

    /// <summary>The shortest sword swing's length, the least gap any sword swing can follow another at.</summary>
    public static float ShortestSwordSwingSeconds
    {
        get
        {
            var shortest = float.PositiveInfinity;
            foreach (var swing in SwordSwings.All)
                shortest = MathF.Min(shortest, SwordDuration(swing));
            return shortest;
        }
    }

    // Charged throw (right-click in the air with a throwable). While held, the right arm
    // rises forward-up overhead into a cocked pre-throw with the elbow extending on the
    // way up, eased by the charge amount so the raise reads as slow. The cock goes the
    // forward way (never backward): swinging back would drag the hand down past the leg
    // and leave it hanging behind the back. Absolute joint targets (not deltas) so the
    // pose is the same held or empty-handed. On release the arm strikes fast from the
    // exact release pose through a follow-through, then settles slowly back to rest —
    // one direction change, which reads as follow-through rather than a bounce.
    public const float ThrowDuration = 0.55f;
    // A staff cast (cosmetic): the right arm raises the staff over the head-front, thrusts it forward with
    // a small lean, recoils a little and eases back to rest (CastMotion).
    public const float CastDuration = 0.45f;

    // How fast a held channel's pose eases in and out, per second
    private const float ChannelHoldRate = 9f;
    private const float BlossomRate = 8f;
    // First-person framing: straight-hanging arms sit ~66 degrees below the view center,
    // invisible until you pitch well down, and hide behind the chest when you do. Resting
    // them slightly forward with bent elbows and a touch of inward yaw parks the hands in
    // front of the chest, visible at the bottom of the view. Positive X rotation is
    // forward (the model faces -Z, so +pitch moves a hanging hand toward -Z).
    public const float RestShoulderForward = 0.25f;
    public const float RestElbow = 0.30f;
    public const float ArmInwardYaw = 0.12f;

    // Carrying pose: with something held, the right arm rises so the hand (and the item)
    // sits up in view instead of hanging hidden inside the arm's silhouette.
    public const float HoldShoulder = 0.5f;
    public const float HoldElbow = 1.0f;

    private float _walkPhase;
    private float _moveBlend;
    private float _runBlend;
    private float _airBlend;
    private float _airRun;
    private float _airVelocity;
    private float _mineT = 1f;
    private float _mineSpeed = 1f;
    private float _mineWeight;
    private bool _pickaxe;

    internal bool Picking => _pickaxe && _mineT < 1f;
    private float _sliceT = 1f;
    private int _sliceDir;
    private float _swordT = 1f;
    private SwordSwing _swordSwing;
    // Seconds the swing in progress lasts: its own length, or an axe chop's, set to the axe's hit pace
    private float _swordSeconds = 1f;
    private bool _swordCharging;
    private float _sliceSeconds = SliceDuration;
    // The pose the timed use in progress (or the last one) holds, and a bow's release: the charge it was
    // let go at and its progress (1 = no release playing)
    private UsePose _usePose;
    internal EatingPose Eating { get; } = new();
    /// <summary>A bandage wound round the forearm, and the strip it leaves there.</summary>
    internal WrapPose Wrap { get; } = new();
    private float _bowReleaseT = 1f;
    private float _bowReleaseCharge;
    private float _bowCarry;
    // A crucible's pour (PourPose): its progress, whether it is flowing, and where into
    private float _pourProgress;
    private bool _pouring;
    private Vector3 _pourTarget;
    // Hit-stop of the punch, slice and sword clocks: a swing that connected holds at its impact pose
    private readonly SwingHitStop _mineStop = new();
    private readonly SwingHitStop _sliceStop = new();
    private readonly SwingHitStop _swordStop = new();
    private float _throwT = 1f;
    private float _castT = 1f;
    private float _channelHold;
    private float _dodgeT = 1f;
    private float? _throwCharge01;
    private float? _useCharge01;
    private float _throwReleaseCharge;
    private float _time;
    private float _holdBlend;
    private float _offhandBlend;
    private float _guardBlend;
    private float _guardTarget;
    private Vector3 _guardRotation;
    // Whether the swing, cast, throw or use that started last is the left hand's (a right-click the offhand took)
    private bool _actionOffhand;

    // Secondary motion. Springs carry their own velocity so a landing, a hit or an item swap rings
    // out instead of easing: the landing dip (positive = body lowered), the hit flinch (positive =
    // thrown backward), the first-person arm lag behind the look and the equip lowering.
    private Spring _landDip = new(3.2f, 0.4f);
    private Spring _flinch = new(5f, 0.3f);
    private Spring _swayYaw = new(3.5f, 0.5f);
    private Spring _swayPitch = new(3.5f, 0.5f);
    private Spring _equip = new(3.2f, 0.55f);
    // The shoulders' rubber-band: each shoulder joint is pulled a little toward where its arm is reaching
    // (see ShoulderReach.PullTarget), through a spring so a sudden thrust or release trails and settles. x, y, z in torso space.
    private readonly Spring[] _pullR = [new(5f, 0.7f), new(5f, 0.7f), new(5f, 0.7f)];
    private readonly Spring[] _pullL = [new(5f, 0.7f), new(5f, 0.7f), new(5f, 0.7f)];
    /// <summary>The farthest a shoulder is ever pulled off its rest place on the torso, in blocks.</summary>
    public const float MaxShoulderPullBlocks = ShoulderReach.MaxShoulderPull;
    private float _crouchBlend;
    private float _swimBlend;
    // Smoothed 0..1 flight amount (flying in Update) and the smoothed flight speed in blocks/s
    private float _flightBlend;
    private float _flightSpeed;
    // Smoothed 0..1 climb amount (climbing in Update) and the hand-over-hand phase, which the climb speed advances
    private float _climbBlend;
    private float _climbPhase;
    // Smoothed 0..1 surface-float amount (floating in Update), at most the swim amount
    private float _floatBlend;
    // Seconds since the last swim stroke began; the stroke is over (the arms rest in front) once it
    // reaches SwimConfig.StrokeSeconds, and the first stroke after entering the water is ready.
    private float _swimT = SwimConfig.StrokeSeconds;
    private float _swimFwd;
    private float _swimSide;
    private float _swimBobTime;
    private float _lookYaw;
    private float _lookPitch;
    private float _bodyYaw;
    private bool _lookKnown;
    private bool _wasAirborne;

    // How far the body may trail the look before it is dragged along, in degrees.
    private const float BodyYawDeadZone = 40f;

    /// <summary>The vertical velocity the last Update was given, in blocks/s (the jump pose reads it).</summary>
    internal float AirVelocity => _airVelocity;
    /// <summary>Smoothed 0..1 sprint amount of the airborne pose.</summary>
    internal float AirRun => _airRun;
    /// <summary>The current punch's weight, 0 light to 1 heavy (see Punch).</summary>
    internal float MineWeight => _mineWeight;
    /// <summary>The charge the last throw was released at, 0..1.</summary>
    internal float ThrowReleaseCharge => _throwReleaseCharge;
    /// <summary>Seconds of Update time, driving the idle arm drift.</summary>
    internal float PoseTime => _time;
    /// <summary>Seconds of Update time driving the swim bob, sculling and flutter.</summary>
    internal float SwimBobTime => _swimBobTime;
    /// <summary>Smoothed forward swim velocity.</summary>
    internal float SwimForward => _swimFwd;
    /// <summary>Smoothed sideways swim velocity.</summary>
    internal float SwimSide => _swimSide;
    /// <summary>Whether SetLook has been called at least once.</summary>
    internal bool LookKnown => _lookKnown;
    /// <summary>The last reported look yaw, in degrees.</summary>
    internal float LookYaw => _lookYaw;
    /// <summary>The trailing body's own yaw, in degrees (the drawn body's while <see cref="BodyYawLags"/> holds and no
    /// ledge has it).</summary>
    internal float TrailingBodyYaw => _bodyYaw;
    /// <summary>The arm lag behind the look's yaw (the sway spring's value).</summary>
    internal float SwayYaw => _swayYaw.Value;
    /// <summary>The arm lag behind the look's pitch (the sway spring's value).</summary>
    internal float SwayPitch => _swayPitch.Value;
    /// <summary>The right shoulder pull spring's x value (unclamped).</summary>
    internal float RightPullX => _pullR[0].Value;
    /// <summary>The left shoulder pull spring's x value (unclamped).</summary>
    internal float LeftPullX => _pullL[0].Value;

    /// <summary>The swim stroke shape and the swim and float leg pose.</summary>
    internal SwimPose Swim { get; }

    /// <summary>The creative-flight leg sway, trail and lean.</summary>
    internal FlightPose Flight { get; }

    /// <summary>A bow's two-handed draw.</summary>
    internal BowPose Bow { get; }

    /// <summary>A crucible's pour into a mold.</summary>
    internal PourPose Pour { get; }

    /// <summary>The hang and climb on a ledge.</summary>
    internal LedgePose Ledge { get; } = new();

    /// <summary>The left arm reaching along a grappling hook's rope.</summary>
    internal ReachPose GrappleArm { get; } = new();

    /// <summary>Both arms on a glider held open overhead, the body hanging under it.</summary>
    internal GlidePose Glide { get; } = new();

    /// <summary>Whether both hands are on a ledge or a glider, so nothing else is drawn in them.</summary>
    internal bool HidesHeld => Ledge.HidesHeld || Glide.HidesHeld;

    /// <summary>The right arm holding a sap extractor against a tap hole.</summary>
    internal ReachPose TapArm { get; } = new();

    /// <summary>The Codex Arcana held open on the right hand.</summary>
    internal BookPose Book { get; } = new();

    /// <summary>The arm and body using a whip.</summary>
    internal WhipPose Whip { get; } = new();

    /// <summary>A rider's seat on a mount.</summary>
    internal RidePose Ride { get; } = new();

    /// <summary>The throw and timed-use arm overrides.</summary>
    internal ThrowPose ThrowArm { get; }

    /// <summary>The body-wide secondary motion.</summary>
    internal SecondaryMotion Secondary { get; }

    /// <summary>The jab's weights and arm solve.</summary>
    internal PunchPose Jab { get; }
    /// <summary>The pose-specific arm frames.</summary>
    internal ArmOverlays Overlays { get; }
    /// <summary>The shoulder pull targets.</summary>
    internal ShoulderReach Reach { get; }
    /// <summary>Assembles the joint pose.</summary>
    internal PoseBuilder Poses { get; }
    /// <summary>The figure of the torso being drawn: what hangs before its chest or is held there keeps clear of it.</summary>
    internal TorsoShape TorsoShape { get; set; }

    /// <summary>The swing of long hair off the head.</summary>
    internal HairSwing Hair { get; }
    /// <summary>The body-part and hand-anchor matrices.</summary>
    internal BodyPartMatrices Matrices { get; }

    /// <summary>Builds the posing components, which read this model's state each call and keep none of their own.</summary>
    public PlayerModel()
    {
        Swim = new SwimPose(this);
        Flight = new FlightPose(this);
        Bow = new BowPose(this);
        Pour = new PourPose(this);
        ThrowArm = new ThrowPose(this);
        Secondary = new SecondaryMotion(this);
        Jab = new PunchPose(this);
        Overlays = new ArmOverlays(this);
        Reach = new ShoulderReach(this);
        Poses = new PoseBuilder(this);
        Hair = new HairSwing(this);
        Matrices = new BodyPartMatrices(this);
    }

    /// <summary>
    /// Whether the left arm is the one animating: an action the offhand took (its right-click placement, use, cast,
    /// throw or draw) is playing. The pose and the arm matrices are then built for the swapped arms (the acting arm in
    /// the right slot with the offhand's carry, the other in the left) and the arm matrices mirrored back onto their
    /// own sides, so every action animates the arm holding the item without a left-handed copy of any of them.
    /// A blade swing is always the main hand's, so it ends the swap.
    /// </summary>
    internal bool ArmsSwapped => _actionOffhand && !IsSlicing && !IsSwordSwinging
        && (_mineT < 1f || _castT < 1f || _throwT < 1f || _bowReleaseT < 1f || _useCharge01.HasValue || Eating.Weight > 0f || Wrap.Weight > 0f
            || _throwCharge01.HasValue);

    /// <summary>Whether the right hand currently holds something; eases the carrying pose in and out.</summary>
    public bool HoldingItem { get; set; }

    /// <summary>Raises the carrying arm for a hanging lantern.</summary>
    public bool HoldingLantern { get; set; }

    /// <summary>How far behind the eye the first-person body is posed: not at all behind a carried lantern or the open
    /// book, which one arm has to reach. The torso and the legs are drawn farther back where the neck would show
    /// (<see cref="NeckClearance"/>). A body that leans (flying, swimming, running) still keeps its shoulders where they are
    /// upright: the lean's own setback goes by the share of this one, so it is never less than that takes.</summary>
    internal float FirstPersonBack
    {
        get
        {
            var reach = HoldingLantern || HoldingOffhandLantern ? 1f : MathUtils.SmoothStep(Book.Held);
            if (reach <= 0f) return FirstPersonBodyBack;
            var lean = Matrices.LeanSetback();
            return FirstPersonBodyBack * (FirstPersonBodyBack * (1f - reach) + lean) / (FirstPersonBodyBack + lean);
        }
    }

    internal float CarryShoulder => HoldingLantern ? LanternConfig.CarryShoulder : HoldShoulder;
    internal float CarryElbow => HoldingLantern ? LanternConfig.CarryElbow : HoldElbow;

    /// <summary>Whether the item the right hand would hold is a bow: it is carried in the left hand instead, low
    /// across the body, and the right arm hangs free for the string.</summary>
    public bool HoldingBow { get; set; }

    /// <summary>
    /// Sets the ledge hold the pose follows (<see cref="LedgePose"/>): its climb progress (0 hanging, 1 standing on top),
    /// or null for none, the yaw of the wall it holds (degrees, the camera's convention; <see cref="LedgeGrip.WallYaw"/>)
    /// and the view's yaw. The body and the head face the wall whatever the look does, the head tilting slightly toward
    /// the view (which the orbit camera turns apart from <see cref="SetLook"/>'s body), and nothing shows in its hands.
    /// </summary>
    public void SetLedge(float? progress, float wallYaw, float lookYaw) => Ledge.Set(progress, wallYaw, lookYaw);

    /// <summary>Sets how the body sits on its mount (<see cref="RidePose"/>), null on foot, the yaw (degrees) it
    /// faces, which the seated body turns to, and how far its seat swayed off its rest place (blocks), which the body
    /// moves with, and how that seat is turned from its rest (null: not at all).</summary>
    public void SetRide(Entities.Taming.RiderPose? pose, float seatYaw, Vector3 sway, Quaternion? tilt = null) =>
        Ride.Set(pose, seatYaw, sway, tilt ?? Quaternion.Identity);

    /// <summary>Sets the grappling hook the left arm reaches along the rope toward (<see cref="ReachPose"/>): whether
    /// one is out, and where it is in the world.</summary>
    public void SetGrapple(bool active, Vector3 hook) => GrappleArm.Set(active, hook);

    /// <summary>Sets the glide the pose follows (<see cref="GlidePose"/>): whether a glider is held open overhead, how far
    /// it banks (-1 left .. 1 right) and how fast it flies (0..1).</summary>
    public void SetGlide(bool open, float bank, float speedShare, bool parachute = false) =>
        Glide.Set(open, bank, speedShare, parachute);

    /// <summary>Sets the tap the right arm reaches for (<see cref="ReachPose"/>): whether a sap extractor in the right
    /// hand drains a tap hole, and the point on the bark it is held against.</summary>
    public void SetTap(bool tapping, Vector3 hole) => TapArm.Set(tapping, hole);

    /// <summary>
    /// Sets the pour the pose follows (<see cref="PourPose"/>): whether a crucible in the right hand is pouring, and the
    /// point it pours onto (a mold's pocket surface, in the world). While it pours the crucible comes down and tips
    /// over toward <paramref name="target"/>; once it stops the motion plays back toward the last target.
    /// </summary>
    public void SetPour(bool pouring, Vector3 target = default)
    {
        _pouring = pouring;
        if (pouring) _pourTarget = target;
    }

    /// <summary>The pour's progress, 0 (carried) to 1 (tipped and running), over <see cref="PourConfig.LowerSeconds"/>
    /// each way.</summary>
    public float PourProgress => _pourProgress;

    /// <summary>Where the newest pour runs to, in the world.</summary>
    public Vector3 PourTarget => _pourTarget;

    /// <summary>Whether the pour is running (its progress rising), rather than stopping or never begun.</summary>
    public bool Pouring => _pouring;

    /// <summary>What the held bow would shoot out of this player's inventory (<see cref="Interaction.BowShot.AmmoIn"/>),
    /// the item drawn nocked on it; 0 where the inventory is not known (a remote player), which shows the bow's own
    /// ammo.</summary>
    public ushort NockedAmmoId { get; set; }

    /// <summary>Smoothed 0..1 amount the selected item is a bow carried in the left hand.</summary>
    public float BowCarry => _bowCarry;

    // What the carried items add to the hanging arms' shoulder flexion and elbow bend: the right arm's own item
    // (nothing for a bow, which the left hand takes), and the left arm's offhand item or the bow
    internal float RightCarryShoulder => _holdBlend * CarryShoulder * (1f - _bowCarry);
    internal float RightCarryElbow => _holdBlend * CarryElbow * (1f - _bowCarry);
    internal float LeftCarryShoulder => _offhandBlend * OffhandCarryShoulder + _bowCarry * BowPose.CarryShoulder;
    internal float LeftCarryElbow => _offhandBlend * OffhandCarryElbow + _bowCarry * BowPose.CarryElbow;

    /// <summary>Whether the left hand currently holds something; eases the left arm's carrying pose in and out.</summary>
    public bool HoldingOffhand { get; set; }

    /// <summary>Raises the left carrying arm for a hanging lantern.</summary>
    public bool HoldingOffhandLantern { get; set; }
    internal float OffhandCarryShoulder => HoldingOffhandLantern ? LanternConfig.CarryShoulder : HoldShoulder;
    internal float OffhandCarryElbow => HoldingOffhandLantern ? LanternConfig.CarryElbow : HoldElbow;

    /// <summary>Smoothed 0..1 amount the left arm carries its item.</summary>
    public float OffhandBlend => _offhandBlend;

    /// <summary>Smoothed 0..1 amount of the guard pose: the shield arm (or the sword arm) raised across the body.</summary>
    public float GuardBlend => _guardBlend;

    /// <summary>Whether the guard is raised in the left hand (a shield) rather than the right (a sword).</summary>
    public bool GuardOffhand { get; private set; }

    /// <summary>Sets the guard the pose follows: how far it is raised (0..1, <see cref="Guard.PlayerGuard.RaiseProgress"/>),
    /// in which hand, and how the raised item is turned (<see cref="Items.GuardProfile.RaisedRotation"/>). A lowered
    /// guard keeps the last hand and turn while the pose eases out.</summary>
    public void SetGuard(float raise, bool offhand, Vector3 raisedRotation = default)
    {
        _guardTarget = MathUtils.Clamp01(raise);
        if (_guardTarget <= 0f) return;
        GuardOffhand = offhand;
        _guardRotation = raisedRotation;
    }

    /// <summary>Smoothed 0..1 carrying amount.</summary>
    public float HoldBlend => _holdBlend;

    /// <summary>The shape being posed: pivots, cubes and skin. Swapped for the file rig at startup.</summary>
    public PlayerRig Rig { get; set; } = PlayerRig.BuiltIn();

    /// <summary>0 when a mine hit just landed, 1 when the hand is back at rest.</summary>
    public float MineT => _mineT;

    /// <summary>Whether a slice swing is currently playing.</summary>
    public bool IsSlicing => _sliceT < 1f;

    /// <summary>Whether a sword swing is currently playing.</summary>
    public bool IsSwordSwinging => _swordT < 1f;

    /// <summary>Progress of the active sword swing: 0 at the wind-up, 1 when it has finished.</summary>
    public float SwordProgress => _swordT;

    /// <summary>The sword swing playing, or the last one played.</summary>
    public SwordSwing ActiveSwordSwing => _swordSwing;

    /// <summary>What the right arm, the body and the held blade do this frame for the blade swing in progress (the
    /// slice's or the sword's) or the whip in use, or <see cref="BladeSwingFrame.None"/> with none.</summary>
    internal BladeSwingFrame Blade => IsSlicing
        ? SliceMotion.FrameAt(_sliceT, _sliceDir)
        : IsSwordSwinging ? SwordMotion.FrameAt(_swordT, _swordSwing) : Whip.Frame;

    /// <summary>Whether a throw swing is currently playing.</summary>
    public bool IsThrowing => _throwT < 1f;

    /// <summary>Progress of the active throw swing: 0 at release, 1 when it has finished.</summary>
    public float ThrowProgress => _throwT;

    /// <summary>Whether a staff cast's gesture is currently playing.</summary>
    public bool IsCasting => _castT < 1f;

    /// <summary>Whether the body holds a channel with its staff: the arm then settles out ahead with the staff
    /// leveled at what it is aimed at (<see cref="ChannelHold"/>, <see cref="CastMotion"/>) until it is let go.</summary>
    public bool Channeling { get; set; }

    /// <summary>Whether the body charges a spell in its staff, which holds the staff's blossom open
    /// (<see cref="BlossomOpen"/>).</summary>
    public bool ChargingSpell { get; set; }

    /// <summary>How far the blossom of a staff that has one (<see cref="Content.Models.HeldModel.Petals"/>) is open, 0..1:
    /// it opens for a cast's gesture and stays open while a spell is charged or a channel held.</summary>
    public float BlossomOpen { get; private set; }

    /// <summary>How far the held channel's pose has eased in, 0..1.</summary>
    public float ChannelHold => _channelHold;

    /// <summary>Whether the cast gesture playing (or the last one) is a cast on yourself: the staff folds toward the
    /// body instead of thrusting out (<see cref="CastMotion"/>).</summary>
    public bool CastOnSelf { get; private set; }

    /// <summary>Progress of the cast gesture: 0 as it starts, 1 when it has finished (also with none playing).</summary>
    public float CastProgress => _castT;

    /// <summary>Whether a dodge's slide (<see cref="DodgeMotion"/>) is playing.</summary>
    public bool IsDodging => _dodgeT < 1f;

    /// <summary>Progress of the dodge: 0 as it starts, 1 when it has finished (also with none playing).</summary>
    public float DodgeProgress => _dodgeT;

    /// <summary>The direction of the dodge playing, or of the last one played.</summary>
    public DodgeDirection DodgeDirection { get; private set; }

    /// <summary>Whether a dodge leans the whole body over about its feet (the default). Off for the local player's
    /// first-person body, which would swing out from under the eye; its limbs still take the slide.</summary>
    public bool DodgeLeans { get; set; } = true;

    /// <summary>Starts a dodge's slide toward <paramref name="direction"/> (<see cref="DodgeMotion"/>),
    /// lasting <see cref="CombatConfig.DodgeSeconds"/> like the dodge itself. Cosmetic.</summary>
    public void StartDodge(DodgeDirection direction)
    {
        DodgeDirection = direction;
        _dodgeT = 0f;
    }

    /// <summary>Charge the arm is cocked to, or null when no throw is being aimed.</summary>
    public float? ThrowCharge => _throwCharge01;

    /// <summary>The timed-use pose's charge 0..1, or null when no use is charging (see
    /// <see cref="ThrowPose.WithUse"/>).</summary>
    public float? UseCharge => _useCharge01;

    /// <summary>Progress of the active slice swing: 0 at the wind-up, 1 when it has finished.</summary>
    public float SliceProgress => _sliceT;

    /// <summary>True while a swing that connected is held at its impact pose (see <see cref="HitStop"/>).</summary>
    public bool IsHitStopped => _mineStop.IsHolding || _sliceStop.IsHolding || _swordStop.IsHolding;

    /// <summary>
    /// The swing in progress (the slice or sword swing if one plays, else the punch) connected with a mob: it
    /// holds at its impact pose for <paramref name="seconds"/> once it gets there, then replays the rest faster so
    /// it still ends on time (<see cref="SwingHitStop"/>). Ignored with no swing in progress, so a call
    /// can never freeze a later swing; a new swing drops any hold the last one had.
    /// </summary>
    public void HitStop(float seconds)
    {
        if (IsSlicing)
            _sliceStop.Request(seconds);
        else if (IsSwordSwinging)
            _swordStop.Request(seconds);
        else if (_mineT < 1f)
            _mineStop.Request(seconds);
    }

    /// <summary>
    /// Degrees the pose adds to the held item's own display rotation, in the item JSON's <c>[pitch, yaw, roll]</c>
    /// order (what <c>Item.DisplayMatrix</c> and DevStudio's Rot sliders take), so a value found by sliding
    /// them at a frame of an animation transfers here unchanged. Zero at rest; through the main part of a blade swing
    /// it is that swing's mid-cut turn (<see cref="SliceMotion.SliceBladeDisplayYawDegrees"/>,
    /// <see cref="SliceMotion.SliceBladeDisplayRollDegrees"/> for the slice, the yaw mirrored for the return swing;
    /// <see cref="SwordMotion"/>'s for the sword). The main hand's alone: the left hand never swings a blade. A raised
    /// guard's turn is separate (<see cref="GuardRotationOffset"/>), since it turns the item about the palm.
    /// </summary>
    public Vector3 HeldItemRotationOffset =>
        Blade.DisplayOffset + new Vector3(0f, 0f, CastMotion.StaffTilt(_castT, _channelHold, CastOnSelf));

    /// <summary>
    /// Degrees a raised guard adds to the display rotation of the item in the main hand, or the left hand when
    /// <paramref name="offhand"/>, in the same <c>[pitch, yaw, roll]</c> order: the guarding item's own
    /// <see cref="Items.GuardProfile.RaisedRotation"/> eased in with the guard, zero for the other hand.
    /// <see cref="HeldItemPose.Turned"/> applies it about the palm, so the grip stays in the fist.
    /// </summary>
    public Vector3 GuardRotationOffset(bool offhand) =>
        offhand == GuardOffhand ? _guardRotation * _guardBlend : Vector3.Zero;

    /// <summary>Smoothed 0..1 movement amount driving the swing amplitude.</summary>
    public float MoveBlend => _moveBlend;

    /// <summary>Smoothed 0..1 running amount driving the larger run-cycle amplitudes.</summary>
    public float RunBlend => _runBlend;

    /// <summary>Smoothed 0..1 airborne amount blending the ground cycle into the jump pose.</summary>
    public float AirBlend => _airBlend;

    /// <summary>Smoothed 0..1 crouch amount (<c>sneaking</c> in <see cref="Update"/>).</summary>
    public float CrouchBlend => _crouchBlend;

    /// <summary>Smoothed 0..1 swimming amount (<c>swimming</c> in <see cref="Update"/>).</summary>
    public float SwimBlend => _swimBlend;

    /// <summary>Smoothed 0..1 flying amount (<c>flying</c> in <see cref="Update"/>).</summary>
    public float FlightBlend => _flightBlend;

    /// <summary>The smoothed flight speed as a 0..1 share of the speed the pose is fully trailed at
    /// (see <see cref="FlightPose.SpeedShare"/>).</summary>
    public float FlightSpeedShare => FlightPose.SpeedShare(_flightSpeed);

    /// <summary>
    /// Smoothed 0..1 surface-float amount: eases in while <c>floating</c> in <see cref="Update"/> with no
    /// stroke under way, out during a stroke and once the body stops floating. Never above
    /// <see cref="SwimBlend"/>, since the float pose is laid over the swim pose.
    /// </summary>
    public float FloatBlend => MathF.Min(_floatBlend, _swimBlend);

    /// <summary>Smoothed 0..1 climb amount: eases in while <c>climbing</c> in <see cref="Update"/> (a body on a rope).</summary>
    public float ClimbBlend => _climbBlend;

    /// <summary>The hand-over-hand phase of the climb in radians, advanced by the climb speed, so the hands hold
    /// still on a body that hangs.</summary>
    public float ClimbPhase => _climbPhase;

    /// <summary>
    /// How far through the current swim stroke the arms are, 0 at the thrust out to the sides and 1
    /// once they have crept back to the front (also while no stroke is under way).
    /// </summary>
    public float SwimStrokeProgress => MathUtils.Clamp01(_swimT / SwimConfig.StrokeSeconds);

    /// <summary>
    /// When true the model starts its own strokes while it swims and moves (a remote player, whose
    /// strokes are not reported); the local player is told by <see cref="TriggerSwimStroke"/> instead.
    /// </summary>
    public bool AutoSwimStroke { get; set; }

    /// <summary>A swim stroke just started (the physics kicked the swimmer): the arms thrust out from the front.</summary>
    public void TriggerSwimStroke() => _swimT = 0f;

    /// <summary>The landing spring's displacement: positive while the body is squatting from an impact.</summary>
    public float LandingDip => _landDip.Value;

    /// <summary>The gait clock in radians, only ever growing: the hips swing by its sine, so a foot
    /// strikes the ground each time that sine peaks, at π/2 + kπ (twice a stride). The footstep dust
    /// fires on those crossings (<see cref="FootstepDust.FootfallsBetween"/>).</summary>
    public float WalkPhase => _walkPhase;

    /// <summary>The hit flinch spring: positive while the torso is thrown back, negative while it is thrown forward.</summary>
    public float Flinch => _flinch.Value;

    /// <summary>The equip spring: 1 right after <see cref="NotifyEquip"/> (arm lowered) settling to 0.</summary>
    public float EquipLowering => _equip.Value;

    /// <summary>0..1 how far the body has fallen over in a death (set by the world while it plays).</summary>
    public float DeathFall { get; set; }

    /// <summary>
    /// When true the body trails the look: it only turns once the look is more than a dead zone away
    /// and then catches up, and the head turns on its own meanwhile. Off (the body always faces the
    /// look) for the first-person body, whose fist and held item are aimed along the view.
    /// </summary>
    public bool BodyYawLags { get; set; }

    /// <summary>The yaw (degrees, the camera's convention) the body is drawn facing.</summary>
    public float BodyYaw => DrawnBodyYaw(_lookYaw);

    /// <summary>
    /// The yaw (degrees) the body, and so the hand anchor, is posed at for the look yaw
    /// <paramref name="yawDeg"/> passed to <see cref="GetPartMatrix"/>: the trailing body's own yaw
    /// while <see cref="BodyYawLags"/> holds and a look is known, the passed yaw otherwise.
    /// </summary>
    internal float DrawnBodyYaw(float yawDeg)
    {
        var free = BodyYawLags && _lookKnown ? _bodyYaw : yawDeg;
        // A rider's body faces its mount as the seat blends in; the head still turns to the look
        free += WrapDegrees(Ride.SeatYaw - free) * Ride.Blend;
        // A ledge turns the body to its wall as its pose blends in, and back to the free yaw as it blends out
        return free + WrapDegrees(Ledge.WallYaw - free) * Ledge.Blend;
    }

    /// <summary>
    /// Reports the current look. The change since the last call lags the arms behind the turn (the
    /// viewmodel sway) and, with <see cref="BodyYawLags"/>, drives the body-yaw follow. Call once a
    /// frame before <see cref="Update"/>.
    /// </summary>
    public void SetLook(float yawDeg, float pitchDeg)
    {
        if (_lookKnown)
        {
            var dYaw = WrapDegrees(yawDeg - _lookYaw);
            var dPitch = pitchDeg - _lookPitch;
            // The arms trail the view: turn right and the arm swings left; look up and it sinks.
            _swayYaw.Value = Math.Clamp(_swayYaw.Value + MathUtils.ToRadians(dYaw) * 0.55f, -0.4f, 0.4f);
            _swayPitch.Value = Math.Clamp(_swayPitch.Value - MathUtils.ToRadians(dPitch) * 0.55f, -0.4f, 0.4f);
        }
        else
        {
            _bodyYaw = yawDeg;
        }
        _lookYaw = yawDeg;
        _lookPitch = pitchDeg;
        _lookKnown = true;
    }

    /// <summary>A different item was just selected: the hand dips and springs back up with it.</summary>
    public void NotifyEquip() => _equip.Value = 1f;

    /// <summary>
    /// The body took a hit. <paramref name="fromFront"/> is +1 for a blow from the front (the torso is
    /// thrown back), -1 from behind (thrown forward), 0 for a hit with no direction (a fall, lava),
    /// which just rocks it back a little.
    /// </summary>
    public void Hurt(float fromFront = 0f)
    {
        var direction = fromFront == 0f ? 0.5f : Math.Clamp(fromFront, -1f, 1f);
        _flinch.Impulse(5.5f * direction);
    }

    internal static float WrapDegrees(float degrees) => degrees - MathF.Round(degrees / 360f) * 360f;

    /// <summary>
    /// Advances the walk cycle and the mine swing. <paramref name="horizontalSpeed"/> is in
    /// blocks/s (the camera's XZ displacement per second); standing still eases the limbs
    /// back to rest instead of snapping. <paramref name="sprinting"/> selects the larger
    /// run cycle, and <paramref name="grounded"/> gates both it and the jump pose — callers
    /// pass true while swimming or flying so those stay out of the air pose.
    /// <paramref name="verticalVelocity"/> in blocks/s shapes the jump: rising tucks the
    /// knees, falling extends toward landing. <paramref name="floating"/> (with
    /// <paramref name="swimming"/>) is a body at rest at the top of deep water
    /// (<see cref="WaterPhase.Float"/>): the upright surface-float pose eases in over the swim pose,
    /// except while a stroke is under way. <paramref name="flying"/> is creative flight, whose pose
    /// (the legs trailing, the lean) follows <paramref name="flightSpeed"/>, the body's whole speed in
    /// blocks/s. <paramref name="climbing"/> is a body on a rope (callers pass it grounded, so no air pose): the
    /// arms go up the rope hand over hand at <paramref name="verticalVelocity"/>.
    /// </summary>
    public void Update(float deltaTime, float horizontalSpeed, bool sprinting = false, bool grounded = true,
        float verticalVelocity = 0f, bool sneaking = false, bool swimming = false,
        float swimForward = 0f, float swimSide = 0f, bool floating = false,
        bool flying = false, float flightSpeed = 0f, bool climbing = false)
    {
        if (deltaTime <= 0f) return;
        _time += deltaTime;
        _climbBlend = MathUtils.Damp(_climbBlend, climbing ? 1f : 0f, PlayerConfig.ClimbBlendRate, deltaTime);
        if (climbing) _climbPhase += verticalVelocity * PlayerConfig.ClimbReachPerBlock * deltaTime;

        // A landing hits the dip spring in proportion to the fall speed the frame before.
        var airborne = !grounded;
        if (_wasAirborne && !airborne && _airVelocity < -2.5f)
            _landDip.Impulse(MathF.Min(-_airVelocity, 20f));
        _wasAirborne = airborne;
        _landDip.Step(0f, deltaTime);
        _flinch.Step(0f, deltaTime);
        _swayYaw.Step(0f, deltaTime);
        _swayPitch.Step(0f, deltaTime);
        _equip.Step(0f, deltaTime);
        var pullR = Reach.PullTarget(right: true);
        var pullL = Reach.PullTarget(right: false);
        for (var i = 0; i < 3; i++)
        {
            _pullR[i].Step(pullR[i], deltaTime);
            _pullL[i].Step(pullL[i], deltaTime);
        }
        _crouchBlend = MathUtils.Damp(_crouchBlend, sneaking ? 1f : 0f, 12f, deltaTime);
        _swimBlend = MathUtils.Damp(_swimBlend, swimming ? 1f : 0f, 6f, deltaTime);
        _flightBlend = MathUtils.Damp(_flightBlend, flying ? 1f : 0f, PlayerConfig.FlightBlendRate, deltaTime);
        _flightSpeed = MathUtils.Damp(_flightSpeed, flying ? flightSpeed : 0f, PlayerConfig.FlightSpeedEaseRate, deltaTime);
        _swimBobTime += deltaTime;
        _swimT += deltaTime;
        if (swimming && AutoSwimStroke && _swimT >= SwimConfig.StrokeSeconds && horizontalSpeed > 0.8f)
            _swimT = 0f;
        // The float pose shows at rest; a stroke (a floater swimming off) hands the body to the swim pose
        _floatBlend = MathUtils.Damp(_floatBlend,
            floating && swimming && SwimStrokeProgress >= 1f ? 1f : 0f, SwimPose.FloatBlendRate, deltaTime);
        // The body tips toward where the swimmer is heading, so these follow the velocity.
        _swimFwd = MathUtils.Damp(_swimFwd, swimming ? swimForward : 0f, 8f, deltaTime);
        _swimSide = MathUtils.Damp(_swimSide, swimming ? swimSide : 0f, 8f, deltaTime);

        if (BodyYawLags && _lookKnown)
        {
            var offset = WrapDegrees(_lookYaw - _bodyYaw);
            // Outside the dead zone the body is dragged along; inside it only drifts after a moving
            // player, quicker the faster they go.
            if (MathF.Abs(offset) > BodyYawDeadZone)
                _bodyYaw = _lookYaw - MathF.Sign(offset) * BodyYawDeadZone;
            var follow = MathUtils.Lerp(1.2f, 9f, MathUtils.Clamp01(horizontalSpeed / 2f));
            _bodyYaw += WrapDegrees(_lookYaw - _bodyYaw) * (1f - MathF.Exp(-follow * deltaTime));
        }

        var target = MathUtils.Clamp01(horizontalSpeed / PoseBuilder.WalkSpeedRef);
        _moveBlend = MathUtils.Damp(_moveBlend, target, PoseBuilder.MoveBlendRate, deltaTime);
        var runTarget = sprinting && grounded && horizontalSpeed > 0.5f ? 1f : 0f;
        _runBlend = MathUtils.Damp(_runBlend, runTarget, PoseBuilder.RunBlendRate, deltaTime);
        _airBlend = MathUtils.Damp(_airBlend, grounded ? 0f : 1f, PoseBuilder.AirBlendRate, deltaTime);
        _airRun = MathUtils.Damp(_airRun, sprinting && horizontalSpeed > 0.5f ? 1f : 0f,
            PoseBuilder.RunBlendRate, deltaTime);
        _airVelocity = verticalVelocity;
        _holdBlend = MathUtils.Damp(_holdBlend, HoldingItem ? 1f : 0f, PoseBuilder.MoveBlendRate, deltaTime);
        _offhandBlend = MathUtils.Damp(_offhandBlend, HoldingOffhand ? 1f : 0f, PoseBuilder.MoveBlendRate, deltaTime);
        _bowCarry = MathUtils.Damp(_bowCarry, HoldingItem && HoldingBow ? 1f : 0f, PoseBuilder.MoveBlendRate, deltaTime);
        // A pour runs on at an even pace (PourPose eases its stages), and only while something is in hand to pour
        var pourStep = deltaTime / PourConfig.LowerSeconds;
        _pourProgress = _pouring && HoldingItem
            ? MathF.Min(1f, _pourProgress + pourStep)
            : MathF.Max(0f, _pourProgress - pourStep);
        _guardBlend = MathUtils.Damp(_guardBlend, _guardTarget, ArmOverlays.GuardBlendRate, deltaTime);
        Ledge.Step(deltaTime);
        GrappleArm.Update(deltaTime);
        Glide.Step(deltaTime);
        TapArm.Update(deltaTime);
        Ride.Step(deltaTime);
        Book.Step(deltaTime);
        Whip.Step(deltaTime);

        // Stride rate grows with speed so feet roughly keep up with the ground, plus an
        // extra kick while running so the cadence lifts beyond a sped-up walk.
        _walkPhase += deltaTime * PoseBuilder.GaitSpeedScale * (4f + horizontalSpeed * 0.9f + _runBlend * PoseBuilder.RunStrideBoost);

        // The punch's impact pose is full extension, the slice's where the sweep crosses the aim
        if (_mineT < 1f)
            _mineT = _mineStop.Advance(_mineT, deltaTime, _mineSpeed / MineDuration, PunchPose.PunchStrikeEnd);

        if (_sliceT < 1f)
            _sliceT = _sliceStop.Advance(_sliceT, deltaTime, 1f / _sliceSeconds, SliceImpactProgress);

        // A charging heavy blow rises through its wind-up and holds at the top until it is released
        if (_swordCharging)
            _swordT = MathF.Min(_swordT + deltaTime / _swordSeconds, SwordMotion.ChargeHoldProgress(_swordSwing));
        else if (_swordT < 1f)
            _swordT = _swordStop.Advance(_swordT, deltaTime, 1f / _swordSeconds, SwordImpactProgress(_swordSwing));

        if (_throwT < 1f)
            _throwT = Math.Min(1f, _throwT + deltaTime / ThrowDuration);

        if (_castT < 1f)
            _castT = Math.Min(1f, _castT + deltaTime / CastDuration);
        _channelHold = MathUtils.Damp(_channelHold, Channeling ? 1f : 0f, ChannelHoldRate, deltaTime);
        BlossomOpen = MathUtils.Damp(BlossomOpen, Channeling || ChargingSpell ? 1f : CastMotion.Weight(_castT),
            BlossomRate, deltaTime);

        if (_dodgeT < 1f)
            _dodgeT = Math.Min(1f, _dodgeT + deltaTime / CombatConfig.DodgeSeconds);

        if (!_useCharge01.HasValue) Eating.Lower(deltaTime);
        Wrap.Step(deltaTime);
        if (_bowReleaseT < 1f)
            _bowReleaseT = Math.Min(1f, _bowReleaseT + deltaTime / BowPose.ReleaseSeconds);
    }

    /// <summary>
    /// Starts one hand swing (a mining hit just landed). <paramref name="weight"/> is 0 for a light
    /// swing (bare hand, a quick tool) up to 1 for a heavy one (a slow tool): a heavy swing takes
    /// longer and leans the body harder into the blow.
    /// </summary>
    public void Punch(float weight = 0f, bool offhand = false)
    {
        _actionOffhand = offhand;
        _pickaxe = false;
        _mineWeight = MathUtils.Clamp01(weight);
        _mineSpeed = MathUtils.Lerp(1f, 0.7f, _mineWeight);
        _mineT = 0f;
        _mineStop.Reset();
    }

    /// <summary>Play the full pick stroke inside one hit interval. Leave frame slack for repeated hits
    /// and let a stroke already in flight finish if another target is acquired early.</summary>
    internal void SwingPickaxe(float gap, bool offhand = false)
    {
        if (Picking && _actionOffhand == offhand && _mineT < PickaxeMotion.RecoveryEnd) return;
        Punch(offhand: offhand);
        _pickaxe = true;
        _mineSpeed = MineDuration / Math.Clamp(gap, PlayerConfig.PickMinSeconds, PlayerConfig.PickMaxSeconds);
    }

    /// <summary>
    /// Starts a slice swing: <paramref name="direction"/> is +1 for right-to-left and -1 for the
    /// left-to-right return. The arm's sweep and lift and the blade roll ride
    /// <see cref="SliceProgress"/>.
    /// </summary>
    public void StartSlice(int direction, float seconds = SliceDuration)
    {
        _actionOffhand = false;
        _sliceSeconds = MathF.Max(seconds, 0.05f);
        _sliceDir = direction;
        _sliceT = 0f;
        _sliceStop.Reset();
        // One blade swing at a time: a slice cuts short a sword swing still playing (the item changed)
        _swordT = 1f;
    }

    /// <summary>
    /// Starts one swing of the sword's chain (<see cref="SwordSwing"/>). Its arm, body and blade ride
    /// <see cref="SwordProgress"/> through <see cref="SwordMotion"/>; a slice still playing is cut short.
    /// <paramref name="pace"/> stretches it (<see cref="Combat.SwordPace"/>).
    /// </summary>
    public void StartSword(SwordSwing swing, float pace = 1f)
    {
        _actionOffhand = false;
        _swordSwing = swing;
        _swordSeconds = SwordDuration(swing) * pace;
        _swordT = 0f;
        _swordCharging = false;
        _swordStop.Reset();
        _sliceT = 1f;
    }

    /// <summary>Raises the blade for a heavy blow (<see cref="SwordSwing.Heavy"/>): it rises through the blow's wind-up
    /// and holds overhead until <see cref="ReleaseSwordCharge"/> brings it down or <see cref="CancelSwordCharge"/>
    /// lowers it.</summary>
    public void StartSwordCharge(float pace = 1f)
    {
        StartSword(SwordSwing.Heavy, pace);
        _swordCharging = true;
    }

    /// <summary>Whether a heavy blow is held up, charging.</summary>
    public bool IsChargingSword => _swordCharging;

    /// <summary>Brings a charging heavy blow down: the swing plays on from where the blade is, so one let go before it
    /// reached the top rises the rest of the way first.</summary>
    public void ReleaseSwordCharge() => _swordCharging = false;

    /// <summary>Drops a charging heavy blow without striking (the item switched away, a guard raised).</summary>
    public void CancelSwordCharge()
    {
        if (!_swordCharging) return;
        _swordCharging = false;
        _swordT = 1f;
    }

    /// <summary>Cuts short the slice or sword swing in flight, charged or not (a guard came up): the arm is free at
    /// once and nothing more of the swing plays. A whip in use comes down.</summary>
    public void CancelBladeSwing()
    {
        _swordCharging = false;
        _swordT = 1f;
        _sliceT = 1f;
        Whip.Lower();
    }

    /// <summary>
    /// Starts an axe's chop (<see cref="SwordSwing.AxeChop"/>) lasting <paramref name="seconds"/>, the
    /// pace of the axe's hits, so the blow comes down as a hit lands and the next wind-up follows at once.
    /// </summary>
    public void StartAxeChop(float seconds)
    {
        StartSword(SwordSwing.AxeChop);
        _swordSeconds = MathF.Max(seconds, 0.05f);
    }

    /// <summary>
    /// Starts a hammer's blow on a work station (<see cref="SwordSwing.HammerStrike"/>) lasting
    /// <paramref name="seconds"/>: its own length, or the hammer's hit gap when that is shorter.
    /// </summary>
    public void StartHammerStrike(float seconds)
    {
        StartSword(SwordSwing.HammerStrike);
        _swordSeconds = MathF.Max(seconds, 0.05f);
    }

    /// <summary>Starts the slow overhead blow of an axe splitting a log on a stump (<see cref="SwordSwing.AxeSplit"/>).</summary>
    public void StartAxeSplit() => StartSword(SwordSwing.AxeSplit);

    /// <summary>Starts the staff cast's gesture (<see cref="CastMotion"/>): the staff raised and thrust forward, or
    /// raised and folded toward the body for a cast <paramref name="onSelf"/>. Cosmetic.</summary>
    public void Cast(bool offhand = false, bool onSelf = false)
    {
        _actionOffhand = offhand;
        CastOnSelf = onSelf;
        _castT = 0f;
    }

    /// <summary>How far the given hand (the left when <paramref name="offhand"/>) is wound up for a throw, 0..1: the
    /// cocked arm's weight on the hand that throws, 0 on the other. A point-first throwable aims by it
    /// (<see cref="HeldItemPose.Aimed"/>).</summary>
    internal float ThrowAimWeight(bool offhand) => offhand == _actionOffhand ? ThrowArm.ThrowArmWeight() : 0f;

    public void StartThrowCharge(bool offhand = false)
    {
        _actionOffhand = offhand;
        _throwCharge01 = 0f;
    }

    /// <summary>Starts the timed-use pose (see <see cref="VoxelEngine.Interaction.RightClickAction.TryBeginUseCharge()"/>);
    /// <paramref name="itemId"/> is the item used, which a wound strip takes its colors from.</summary>
    public void StartUseCharge(UsePose pose = UsePose.Raise, bool offhand = false, ushort itemId = 0)
    {
        _actionOffhand = offhand;
        _usePose = pose;
        Eating.Reset(drinks: pose == UsePose.Drink);
        if (pose == UsePose.Wrap) Wrap.Start(itemId, offhand);
        else Wrap.Cancel();
        _useCharge01 = 0f;
        _bowReleaseT = 1f;
    }

    /// <summary>The pose the timed use in progress (or the last one) holds.</summary>
    internal UsePose UsePoseActive => _usePose;

    /// <summary>The charge a bow is drawn to (the use charge of a <see cref="UsePose.Bow"/> use), or null with no draw.</summary>
    public float? BowCharge => _usePose == UsePose.Bow ? _useCharge01 : null;

    /// <summary>Progress of a bow's release, 0 at the let-go to 1 when it has settled (also with none playing).</summary>
    public float BowReleaseProgress => _bowReleaseT;

    /// <summary>The charge the last bow release was let go at, 0..1.</summary>
    public float BowReleaseCharge => _bowReleaseCharge;

    /// <summary>Advances the timed-use pose; <paramref name="charge01"/> is the hold's share.</summary>
    public void UpdateUseCharge(float charge01)
    {
        if (!_useCharge01.HasValue) return;
        _useCharge01 = MathUtils.Clamp01(charge01);
        if (_usePose is UsePose.Eat or UsePose.Drink) Eating.SetProgress(_useCharge01.Value);
        if (_usePose == UsePose.Wrap) Wrap.SetProgress(_useCharge01.Value);
    }

    /// <summary>The timed use ran its length and took effect: the pose is let go like <see cref="CancelUseCharge"/>,
    /// and what the use leaves behind stays (a wound strip on the arm).</summary>
    public void CompleteUseCharge()
    {
        if (_useCharge01.HasValue && _usePose == UsePose.Wrap) Wrap.Complete();
        CancelUseCharge();
    }

    /// <summary>Lets the timed-use pose go; the arm eases back to whatever it was doing.</summary>
    public void CancelUseCharge()
    {
        // A bow let go from a real draw snaps back instead of just dropping the pose
        if (_usePose == UsePose.Bow && _useCharge01 is > BowPose.MinReleaseCharge)
        {
            _bowReleaseCharge = _useCharge01.Value;
            _bowReleaseT = 0f;
        }
        _useCharge01 = null;
        Wrap.Cancel();
    }

    public void UpdateThrowCharge(float charge01)
    {
        if (_throwCharge01.HasValue)
            _throwCharge01 = MathUtils.Clamp01(charge01);
    }

    public void CancelThrowCharge() => _throwCharge01 = null;

    public void ReleaseThrow(float charge01, bool offhand = false)
    {
        _actionOffhand = offhand;
        _throwReleaseCharge = MathUtils.Clamp01(charge01);
        _throwCharge01 = null;
        _throwT = 0f;
    }

    /// <summary>Joint angles in radians plus the vertical bob, for this frame.</summary>
    public readonly struct Pose
    {
        public readonly float LeftHip;
        public readonly float RightHip;
        public readonly float LeftKnee;
        public readonly float RightKnee;
        public readonly float LeftShoulder;
        public readonly float RightShoulder;
        public readonly float LeftElbow;
        public readonly float RightElbow;
        public readonly float TorsoPitch;
        public readonly float Bob;

        public Pose(float leftHip, float rightHip, float leftKnee, float rightKnee,
            float leftShoulder, float rightShoulder, float leftElbow, float rightElbow,
            float torsoPitch, float bob)
        {
            LeftHip = leftHip;
            RightHip = rightHip;
            LeftKnee = leftKnee;
            RightKnee = rightKnee;
            LeftShoulder = leftShoulder;
            RightShoulder = rightShoulder;
            LeftElbow = leftElbow;
            RightElbow = rightElbow;
            TorsoPitch = torsoPitch;
            Bob = bob;
        }
    }

    /// <param name="pitchDeg">The camera's look pitch, which the jab is thrown along and nothing
    /// else in the pose is: the hips, knees and torso keep facing the body's own way.</param>
    public Pose GetPose(float pitchDeg = 0f) => Poses.GetPose(pitchDeg);

    /// <summary>
    /// Where a shoulder joint sits relative to its rest place on the torso: the spring-smoothed pull toward where the
    /// arm reaches, in torso space (x right, y up, z back), at most <see cref="ShoulderReach.MaxShoulderPull"/> long.
    /// </summary>
    public Vector3 ShoulderPull(bool right)
    {
        var springs = right ? _pullR : _pullL;
        var pull = new Vector3(springs[0].Value, springs[1].Value, springs[2].Value);
        var length = pull.Length();
        return length > ShoulderReach.MaxShoulderPull ? pull * (ShoulderReach.MaxShoulderPull / length) : pull;
    }

    /// <summary>
    /// World matrices for every part, keyed by mesh name (see <see cref="BodyParts"/>).
    /// Thigh/Shin/UpperArm/Forearm entries are one side's; the caller draws each twice
    /// with the Left/Right matrices. <paramref name="eyePos"/> is the camera eye (feet are
    /// <see cref="Camera.EyeHeight"/> below it), <paramref name="yawDeg"/>/<paramref name="pitchDeg"/>
    /// the camera look. <paramref name="backOffset"/> slides the whole body away from the
    /// facing direction (first-person framing; the shadow pass leaves it at 0).
    /// </summary>
    public Matrix4x4 GetPartMatrix(string part, Vector3 eyePos, float yawDeg, float pitchDeg, float backOffset = 0f)
        => Matrices.GetPartMatrix(part, eyePos, yawDeg, pitchDeg, backOffset);

    /// <summary>How a skirt hangs over the legs, in the space of the <see cref="SkirtDrape.Part"/> matrix.</summary>
    internal SkirtDrape GetSkirtDrape(float pitchDeg) => Matrices.GetSkirtDrape(pitchDeg);

    /// <summary>
    /// How far below the right forearm's pivot the hand sits: the lowest cuboid bottom, so
    /// reshaped forearms carry the grip with them. Negative, in blocks.
    /// </summary>
    public float HandDepth()
    {
        var depth = 0f;
        foreach (var cube in Rig.Parts["ForearmR"].Cubes)
            depth = Math.Min(depth, cube.Min.Y);
        return depth;
    }

    /// <summary>How far the forearm's faces are from its bone: the widest its cuboids at the elbow reach to either side, in
    /// blocks. The hand's own (the fist, the thumb) end below it and do not count.</summary>
    public float ForearmHalfWidth()
    {
        var half = 0f;
        foreach (var cube in Rig.Parts["ForearmR"].Cubes)
        {
            if (cube.Max.Y < 0f) continue;
            half = Math.Max(half, Math.Max(Math.Max(-cube.Min.X, cube.Max.X), Math.Max(-cube.Min.Z, cube.Max.Z)));
        }
        return half;
    }

    /// <summary>
    /// Anchor for a held item: positioned at the right fist so it follows the walk swing
    /// and the punch, but oriented in body space. Parenting the orientation to the
    /// forearm would force absurd display angles the moment the carrying pose raises the
    /// arm (a level tool would need -130 degrees of pitch), so the JSON numbers stay human.
    /// <paramref name="pitchDeg"/> is the camera look the jab is thrown along; it must match the
    /// pitch the body was drawn with or the tool misses the fist it is supposed to sit in.
    /// </summary>
    public Matrix4x4 GetHandAnchorMatrix(Vector3 eyePos, float yawDeg, float backOffset = 0f,
        float pitchDeg = 0f)
        => Matrices.GetHandAnchorMatrix(eyePos, yawDeg, backOffset, pitchDeg);

    /// <summary>The left fist's anchor for the offhand item: positioned at the left fist, oriented in body space like
    /// <see cref="GetHandAnchorMatrix"/>, without the jab and blade terms (the offhand never attacks).</summary>
    public Matrix4x4 GetOffhandAnchorMatrix(Vector3 eyePos, float yawDeg, float backOffset = 0f,
        float pitchDeg = 0f)
        => Matrices.GetOffhandAnchorMatrix(eyePos, yawDeg, backOffset, pitchDeg);

    /// <summary>The matrix a glider's model is drawn with (<see cref="GlidePose.LeafFrame"/>), between the two fists as
    /// they are posed.</summary>
    public Matrix4x4 GetGliderMatrix(Vector3 eyePos, float yawDeg, float backOffset = 0f, float pitchDeg = 0f)
    {
        var right = GetHandAnchorMatrix(eyePos, yawDeg, backOffset, pitchDeg).Translation;
        var left = GetOffhandAnchorMatrix(eyePos, yawDeg, backOffset, pitchDeg).Translation;
        return Glide.LeafFrame((right + left) * 0.5f, -(DrawnBodyYaw(yawDeg) + 90f) * MathF.PI / 180f, pitchDeg);
    }

    /// <summary>Mesh name per draw; arms/legs draw one mesh twice (left + right matrices).</summary>
    public static readonly string[] BodyParts =
        ["Torso", "UpperArmL", "UpperArmR", "ForearmL", "ForearmR", "ThighL", "ThighR", "ShinL", "ShinR", SkirtDrape.Part];

    /// <summary>The head and what hangs off it, which only some characters have (<c>PlayerFigure.HeadParts</c>): the end of a
    /// long beard (<see cref="BeardPose"/>) and long hair (<see cref="HairSwing"/>). They are drawn together: a view that leaves
    /// out the head leaves them out too.</summary>
    public static readonly string[] HeadParts = ["Head", "Beard", .. HairSwing.Parts];

    /// <summary>Every part a character may have, the head included.</summary>
    public static readonly string[] AllParts = [.. BodyParts, .. HeadParts];

    // First-person draws everything but the head. The torso only reads when the eye sits
    // forward of the chest plane (like real eyes forward of the sternum), so the whole
    // body shifts back a touch in the main pass: looking down then shows the shirt front
    // cascading into legs and feet instead of the neck. This is where it stands at the
    // least; NeckClearance moves the torso and the legs on back as far as the view needs. Shadows
    // stay rooted at the true feet so they never detach from the ground.
    public const float FirstPersonBodyBack = 0.2f;

    public static readonly string[] FirstPersonParts =
        ["Torso", "UpperArmL", "UpperArmR", "ForearmL", "ForearmR", "ThighL", "ThighR", "ShinL", "ShinR", SkirtDrape.Part];

    /// <summary>What first person draws with <see cref="UI.GameSettings.HideBodyInFirstPerson"/> on: the arms alone.</summary>
    public static readonly string[] FirstPersonArms = ["UpperArmL", "UpperArmR", "ForearmL", "ForearmR"];

    /// <summary>The body parts the player's own first-person view draws.</summary>
    public static string[] FirstPersonPartsShown(bool hideBody) => hideBody ? FirstPersonArms : FirstPersonParts;
}
