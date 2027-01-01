using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Player.Posing;
using VoxelEngine.Whips;

namespace VoxelEngine.DevStudio;

/// <summary>
/// GL-free state behind DevStudio's player animations (the ITEMS tab): which animation the
/// <see cref="PlayerModel"/> is showing and the synthetic inputs that drive it, so every pose the game
/// can put the player in can be looked at without a world. The modes are data (<see cref="AllModes"/>):
/// <b>continuous</b> poses (idle, walk, run, sneak, a jump loop, swimming) feed the model the speed and
/// state the game would, and <b>one-shots</b> (punch, slice, the sword's cut, back cut and chop, throw, a staff cast, hurt, equip, landing, death) fire
/// the model's own trigger, wait for it to finish, rest <see cref="RestBetweenPlays"/> and fire again,
/// so a swing can be watched repeatedly. Nothing here is a second implementation of an animation: it only
/// calls <see cref="PlayerModel.Update"/> and the triggers the world calls, with the same inputs.
/// </summary>
public sealed class PlayerPreviewState : IPreviewDriver
{
    public const string Idle = "idle";
    /// <summary>Standing until the first blink is over (<see cref="Player.Look.EyeBlink"/>).</summary>
    public const string Blink = "blink";
    public const string Walk = "walk";
    public const string Run = "run";
    public const string Sneak = "sneak";
    public const string Jump = "jump";
    public const string SprintJump = "sprint jump";
    public const string Land = "land";
    public const string Swim = "swim";
    public const string SwimIdle = "swim idle";
    public const string Surface = "surface";
    public const string Fly = "fly";
    public const string Climb = "climb";
    public const string Ledge = "ledge";
    public const string Glide = "glide";
    public const string Parachute = "parachute";
    public const string Ride = "ride";
    public const string FlyRide = "fly ride";
    public const string FlatRide = "flat ride";
    public const string Punch = "punch";
    public const string HeavyPunch = "heavy punch";
    public const string Slice = "slice";
    public const string SliceBack = "slice back";
    public const string Cut = "cut";
    public const string BackCut = "back cut";
    public const string Chop = "chop";
    public const string Axe = "axe";
    public const string AxeSplit = "axe split";
    public const string Hammer = "hammer";
    public const string Reap = "reap";
    public const string Throw = "throw";
    public const string Use = "use";
    public const string Bow = "bow";
    /// <summary>A bandage wound round the forearm until it heals, the strip fading from that moment (select the
    /// bandage for its colors and use time).</summary>
    public const string Bandage = "bandage";
    /// <summary>The same winding let go halfway: the strip unwinds and the arms drop.</summary>
    public const string BandageAbort = "bandage abort";
    public const string Cast = "cast";
    /// <summary>A staff cast on yourself: raised, then folded toward the chest with the tip turned back (select a staff).</summary>
    public const string SelfCast = "self cast";
    public const string Channel = "channel";
    public const string Pour = "pour";
    /// <summary>A sap extractor held to a rubber tree's tap hole while latex runs, then taken away (select the sap
    /// extractor).</summary>
    public const string Tap = "tap";
    /// <summary>The open Codex Arcana held on one hand, raised for a scan and lowered again (select the Codex Arcana).</summary>
    public const string Book = "book";
    public const string Hurt = "hurt";
    public const string Equip = "equip";
    public const string Death = "death";
    public const string Guard = "guard";
    public const string Heavy = "heavy";
    /// <summary>A whip wound up, held to the full and cracked at its full range (select a whip).</summary>
    public const string Whip = "whip";
    /// <summary>A whip wound up and let go before it could strike: it comes down again.</summary>
    public const string WhipCancel = "whip cancel";
    public const string ShieldGuard = "shield guard";
    public const string SlideLeft = "slide left";
    public const string SlideRight = "slide right";
    public const string SlideBack = "slide back";
    public const string SlideBackLeft = "slide back left";
    public const string SlideBackRight = "slide back right";

    /// <summary>Every mode, in the order the debugger lists them.</summary>
    public static readonly IReadOnlyList<string> AllModes =
    [
        Idle, Blink, Walk, Run, Sneak, Jump, SprintJump, Land, Swim, SwimIdle, Surface, Fly, Climb, Ledge, Glide, Parachute, Ride, FlyRide, FlatRide,
        Punch, HeavyPunch, Slice, SliceBack, Cut, BackCut, Chop, Axe, AxeSplit, Hammer, Reap, Throw, Use, Bandage, BandageAbort, Bow, Cast, SelfCast, Channel, Pour, Tap, Book, Hurt, Equip, Death,
        Guard, ShieldGuard, Heavy, Whip, WhipCancel, SlideLeft, SlideRight, SlideBack, SlideBackLeft, SlideBackRight,
    ];

    /// <summary>Seconds a one-shot rests between the end of one play and the next.</summary>
    public const float RestBetweenPlays = 0.6f;

    /// <summary>The short upper-case text a mode's button wears (the longer names do not fit a quarter-width button).</summary>
    public static string LabelOf(string mode) => mode switch
    {
        SprintJump => "S-JUMP",
        SwimIdle => "FLOAT",
        Parachute => "CHUTE",
        FlyRide => "FLY RIDE",
        FlatRide => "FLAT RIDE",
        HeavyPunch => "HEAVY",
        SliceBack => "BACK",
        BackCut => "B-CUT",
        BandageAbort => "UNWRAP",
        ShieldGuard => "SHIELD",
        SlideLeft => "SLIDE L",
        SlideRight => "SLIDE R",
        SlideBack => "SLIDE B",
        SlideBackLeft => "SLIDE BL",
        SlideBackRight => "SLIDE BR",
        SelfCast => "SELF",
        WhipCancel => "W-CANCEL",
        _ => mode.ToUpperInvariant(),
    };

    // The game's own numbers: the walk speed the walk cycle is tuned against, a sprint, a jump's
    // launch speed and the gravity that brings it down (PlayerPhysics), the fall a landing is shown from.
    private const float WalkSpeed = 8f;
    private const float RunSpeed = 12f;
    private const float SneakSpeed = 3.2f;
    private const float JumpSpeed = 11f;
    private const float Gravity = 34f;
    private const float LandingFallSpeed = 15f;
    private const float SwimSpeedAhead = 4f;
    private const float FlyCycleSeconds = 4f;
    // The ledge cycle: a hang, a pull halfway up at the climb speed, the slide back down to the hang, another hang, the
    // whole climb over the top, and a rest standing on it, each leg at the game's own speed (LedgeConfig)
    private const float LedgeHangSeconds = 0.8f;
    private const float LedgeHalfway = 0.5f;
    private const float LedgeStandSeconds = 0.7f;
    private const float LedgeHalfUpSeconds = LedgeHalfway * LedgeGrip.PathLength / LedgeConfig.ClimbSpeed;
    private const float LedgeSlideSeconds = LedgeHalfway * LedgeGrip.PathLength / LedgeConfig.SlideBackSpeed;
    private const float LedgeClimbSeconds = LedgeGrip.PathLength / LedgeConfig.ClimbSpeed;
    private const float LedgeCycleSeconds = 2f * LedgeHangSeconds + LedgeHalfUpSeconds + LedgeSlideSeconds
                                            + LedgeClimbSeconds + LedgeStandSeconds;
    // The glide cycle: opened, a turn to the right and one to the left while it speeds up into a dive and slows again,
    // (a parachute drifts to one side and the other), then folded for the rest
    private const float GlideOpenSeconds = 5f;
    private const float GlideCycleSeconds = 6f;
    private const float GlideSink = 2.4f;
    // How long the throw charge takes to build, how long it is held cocked, how long death holds the body down.
    private const float ThrowChargeSeconds = 0.8f;
    private const float ThrowHoldSeconds = 0.35f;
    // How long the timed-use pose takes to rise and how long it is held before letting go
    private const float UseChargeSeconds = 1.0f;
    private const float UseHoldSeconds = 0.3f;
    // A bow holds its full draw longer, to be looked at, before the release
    private const float BowHoldSeconds = 0.8f;
    private const float DeathHoldSeconds = 0.7f;
    // The bandage modes: the use time with no bandage selected, how long the arms and the fading strip are watched
    // after the heal, and the share of the use the abort mode lets go at
    private const float DefaultWrapSeconds = 1.6f;
    private const float WrapAfterSeconds = 1f;
    private const float WrapAbortShare = 0.55f;
    // A crucible pour holds the button this long, then lets go for the rest of the cycle
    private const float PourHoldSeconds = 1.8f;
    // A held channel's cycle: the cast that starts it, the hold, then let go
    private const float ChannelHoldSeconds = 2f;
    private const float ChannelCycleSeconds = 3f;
    private const float PourCycleSeconds = 3f;
    // The book mode's cycle: read, raised for a scan from BookScanFrom, read again
    private const float BookCycleSeconds = 4f;
    private const float BookScanFrom = 1.5f;
    private const float BookScanUntil = 3f;
    private const float DeathFallSeconds = 0.9f;
    // A guard comes up over a sword's raise time, holds, then drops for the rest of the cycle
    private const float GuardRaiseSeconds = 0.15f;
    private const float GuardHoldSeconds = 1.1f;
    private const float GuardCycleSeconds = 1.6f;
    // A heavy blow is held up charging this long (a sword's charge plus the tap window), then released
    private const float HeavyHoldSeconds = 0.8f;
    // A lash from letting it go until the whip hangs still in the hand again, and the share of the wind-up the cancel mode
    // lets go at
    private const float WhipDownSeconds = 1.3f;
    private const float WhipCancelShare = 0.6f;

    private PlayerModel _model;
    private float _rest;
    private float _clock;
    private float _airTime;
    private bool _jumping;
    private float _throwTimer;
    private bool _throwCharging;
    private float _useTimer;
    private bool _useCharging;
    private float _deathTimer;
    private bool _playing;

    public PlayerPreviewState(PlayerModel model)
    {
        _model = model;
        Mode = Idle;
    }

    /// <summary>The model being posed. It is replaced by a fresh one on <see cref="Restart"/> (so a restart reproduces
    /// the same frames), so a renderer must read it every frame rather than keep it.</summary>
    public PlayerModel Model => _model;

    /// <summary>Whether a one-shot (and the jump loops) replay by themselves after a rest. Off, each plays once and
    /// holds; the <see cref="AnimationClock"/> turns it off and owns the replay.</summary>
    public bool Replay { get; set; } = true;

    /// <summary>
    /// The slice trail the previewed blade leaves. It is fed once per <see cref="Update"/> step on the
    /// preview's own clock (<see cref="Elapsed"/>), never per rendered frame, so an
    /// <see cref="AnimationClock.Seek"/> (restart, then step) rebuilds exactly the trail playing produced;
    /// a paused or finished clock holds the trail as it stands. <see cref="Restart"/> and
    /// <see cref="SetMode"/> clear it.
    /// </summary>
    public SliceTrail Trail { get; } = new();

    /// <summary>Poses the previewed blade for <see cref="Trail"/>; null (the default) feeds no trail.</summary>
    public SliceTrailSampler? TrailSampler { get; set; }

    /// <summary>The previewed whip's lash, fed once per <see cref="Update"/> step like <see cref="Trail"/>.</summary>
    public WhipChain Lash { get; } = new();

    /// <summary>The whip <see cref="Lash"/> belongs to, or null while none is held.</summary>
    public WhipProfile? LashWhip { get; private set; }

    /// <summary>Holds the previewed whip for <see cref="Lash"/>; null (the default) feeds no lash.</summary>
    public WhipSampler? LashSampler { get; set; }

    /// <summary>True for the poses with no start or end (idle, walk, run, sneak, swim): a clock wraps them.</summary>
    public bool IsContinuous => Mode is Idle or Blink or Walk or Run or Sneak or Swim or SwimIdle or Surface or Fly or Climb or Ledge or Glide or Parachute or Ride or FlyRide or FlatRide or Guard or ShieldGuard or Pour or Tap or Book or Channel;

    /// <summary>Seconds one play of the active mode lasts (a cycle for a continuous pose).</summary>
    public float Duration => Mode switch
    {
        Walk or Run or Sneak or Idle or SwimIdle or Ride or FlyRide or FlatRide => 2f,
        Blink => BlinkConfig.MaxGapSeconds + 0.5f,
        // One hand-over-hand cycle up a rope at the climb speed
        Climb => MathF.Tau / (PlayerConfig.ClimbReachPerBlock * PlayerConfig.ClimbSpeed),
        Ledge => LedgeCycleSeconds,
        Glide or Parachute => GlideCycleSeconds,
        // About two slow sculls of the surface float
        Surface => 3f,
        // One slow ramp from hovering up to the full-speed trail and back
        Fly => FlyCycleSeconds,
        Swim => SwimConfig.StrokeSeconds * 2f,
        Jump or SprintJump => 2f * JumpSpeed / Gravity + 0.9f,
        SlideLeft or SlideRight or SlideBack or SlideBackLeft or SlideBackRight => CombatConfig.DodgeSeconds + 0.9f,
        Land => 0.25f + 0.9f,
        Punch => (PickaxeGap ?? PlayerModel.MineDuration) + 0.1f,
        HeavyPunch => PlayerModel.MineDuration / 0.7f + 0.1f,
        Slice or SliceBack => PlayerModel.SliceDuration + 0.1f,
        Cut => PlayerModel.SwordDuration(SwordSwing.Cut) * SwordPace + 0.1f,
        BackCut => PlayerModel.SwordDuration(SwordSwing.BackCut) * SwordPace + 0.1f,
        Chop => PlayerModel.SwordDuration(SwordSwing.Chop) * SwordPace + 0.1f,
        Axe => PlayerModel.SwordDuration(SwordSwing.AxeChop) + 0.1f,
        AxeSplit => PlayerModel.SwordDuration(SwordSwing.AxeSplit) + 0.1f,
        Hammer => PlayerModel.SwordDuration(SwordSwing.HammerStrike) + 0.1f,
        Reap => PlayerModel.SwordDuration(SwordSwing.ScytheReap) + 0.1f,
        Throw => ThrowChargeSeconds + ThrowHoldSeconds + PlayerModel.ThrowDuration + 0.1f,
        Use => (EatingSeconds ?? (UseChargeSeconds + UseHoldSeconds)) + 0.4f,
        Bandage => WrapSeconds + WrapAfterSeconds,
        BandageAbort => WrapSeconds * WrapAbortShare + 0.5f,
        Bow => UseChargeSeconds + BowHoldSeconds + BowPose.ReleaseSeconds + 0.5f,
        Cast or SelfCast => PlayerModel.CastDuration + 0.1f,
        Hurt => 1f,
        Equip => 1.2f,
        Death => DeathFallSeconds + DeathHoldSeconds,
        Guard or ShieldGuard => GuardCycleSeconds,
        Pour or Tap => PourCycleSeconds,
        Book => BookCycleSeconds,
        Channel => ChannelCycleSeconds,
        Heavy => HeavyHoldSeconds + PlayerModel.SwordDuration(SwordSwing.Heavy) * SwordPace + 0.1f,
        Whip or WhipCancel => WhipHeldSeconds + WhipDownSeconds,
        _ => 2f,
    };

    /// <summary>Goes back to the exact start of the active mode: a fresh <see cref="PlayerModel"/> on the same rig.</summary>
    public void Restart()
    {
        _model = new PlayerModel { Rig = _model.Rig, BodyYawLags = _model.BodyYawLags, AutoSwimStroke = _model.AutoSwimStroke };
        Reset();
    }

    // How long a play waits before firing again: a short rest, or never when replay is off.
    private float RestFor(float seconds) => Replay ? seconds : float.MaxValue / 4f;

    /// <summary>The active mode, always one of <see cref="AllModes"/>.</summary>
    public string Mode { get; private set; }

    /// <summary>Seconds fed to <see cref="Update"/> since the last <see cref="SetMode"/>.</summary>
    public float Elapsed => _clock;

    /// <summary>True for the modes that replay a swing or reaction (everything after the swim poses).</summary>
    public bool IsOneShot => Mode is Punch or HeavyPunch or Slice or SliceBack or Cut or BackCut or Chop or Axe or AxeSplit or Hammer or Reap or Throw or Cast or SelfCast or Hurt or Equip or Death or Land;

    /// <summary>Switches to <paramref name="mode"/> (any case); false when there is no such mode.</summary>
    public bool SetMode(string mode)
    {
        foreach (var candidate in AllModes)
        {
            if (!string.Equals(candidate, mode, StringComparison.OrdinalIgnoreCase)) continue;
            Mode = candidate;
            Reset();
            return true;
        }
        return false;
    }

    private void Reset()
    {
        _rest = 0f;
        _clock = 0f;
        _airTime = 0f;
        _jumping = false;
        _throwTimer = 0f;
        _throwCharging = false;
        _useTimer = 0f;
        _useCharging = false;
        _deathTimer = 0f;
        _playing = false;
        // A leftover charge, fall or death from the previous mode must not carry over.
        _model.CancelThrowCharge();
        _model.CancelUseCharge();
        _model.DeathFall = 0f;
        _model.SetGuard(0f, offhand: false);
        _model.SetPour(false);
        _model.SetTap(false, default);
        _model.Book.Scanning = false;
        _model.Channeling = false;
        _model.CancelSwordCharge();
        _model.Whip.Lower();
        Trail.Clear();
        Lash.Clear();
    }

    /// <summary>How the guard modes turn the raised item: the selected item's own
    /// <see cref="VoxelEngine.Items.GuardProfile.RaisedRotation"/>, set by the studio each frame.</summary>
    public Vector3 GuardRotation { get; set; }

    /// <summary>In Punch mode the selected pick uses its mining stroke and hit interval.</summary>
    public float? PickaxeGap { get; set; }

    /// <summary>Duration of a meal or a drink when the selected item is one.</summary>
    public float? EatingSeconds { get; set; }

    /// <summary>How long the selected blade takes over its sword swings (<see cref="Combat.SwordPace"/>).</summary>
    public float SwordPace { get; set; } = 1f;

    /// <summary>Whether the selected item is drunk rather than eaten.</summary>
    public bool Drinks { get; set; }

    /// <summary>The item the bandage modes wind (its sprite colors the strip), 0 for plain linen.</summary>
    public ushort WrapItemId { get; set; }

    /// <summary>How long the bandage modes' use takes: the selected item's own <c>use.seconds</c>.</summary>
    public float WrapSeconds { get; set; } = DefaultWrapSeconds;

    /// <summary>Whether the selected item is the Codex Arcana, which every mode then carries open on one hand.</summary>
    public bool HoldsBook { get; set; }

    /// <summary>Where the pour mode's crucible pours (the mold's surface in the scene), set by the studio.</summary>
    public Vector3 PourTarget { get; set; }

    /// <summary>Where the tap mode's tap hole is (a point on a trunk's bark in front of the body), set by the studio.</summary>
    public Vector3 TapTarget { get; set; }

    /// <summary>Advances the model by <paramref name="deltaTime"/> seconds in the active mode.</summary>
    public void Update(float deltaTime)
    {
        if (deltaTime <= 0f) return;
        _clock += deltaTime;
        _model.HoldingOffhand = Mode == ShieldGuard;
        _model.HoldingItem = !_model.HoldingOffhand;
        _model.Book.Holding = HoldsBook;
        _model.Book.InLeftHand = _model.HoldingOffhand;
        // The wall is the one the preview's body is drawn facing
        _model.SetLedge(Mode == Ledge ? LedgeProgressAt(_clock % LedgeCycleSeconds) : null, DevStudioProgram.BodyYaw,
            DevStudioProgram.BodyYaw);
        var glided = _clock % GlideCycleSeconds / GlideOpenSeconds;
        if (Mode == Parachute)
            _model.SetGlide(glided < 1f, MathF.Sin(glided * MathF.Tau) * GlideConfig.ParachuteLeanShare, 0f, parachute: true);
        else
            _model.SetGlide(Mode == Glide && glided < 1f, MathF.Sin(glided * MathF.Tau),
                0.5f - 0.5f * MathF.Cos(glided * MathF.Tau));
        // In the saddle exactly as the world sets it from the ride (LocalPlayer, RemotePlayer.Ride)
        _model.SetRide(Mode switch { Ride => RiderPose.Astride, FlyRide => RiderPose.Leaning, FlatRide => RiderPose.Flat, _ => null },
            DevStudioProgram.BodyYaw, Vector3.Zero);

        switch (Mode)
        {
            case Walk:
                _model.Update(deltaTime, WalkSpeed);
                break;
            case Run:
                _model.Update(deltaTime, RunSpeed, sprinting: true);
                break;
            case Sneak:
                _model.Update(deltaTime, SneakSpeed, sneaking: true);
                break;
            case Jump:
                Jumping(deltaTime, WalkSpeed, sprinting: false);
                break;
            case SprintJump:
                Jumping(deltaTime, RunSpeed, sprinting: true);
                break;
            case SlideLeft:
                Dodging(deltaTime, DodgeDirection.Left);
                break;
            case SlideRight:
                Dodging(deltaTime, DodgeDirection.Right);
                break;
            case SlideBack:
                Dodging(deltaTime, DodgeDirection.Back);
                break;
            case SlideBackLeft:
                Dodging(deltaTime, DodgeDirection.BackLeft);
                break;
            case SlideBackRight:
                Dodging(deltaTime, DodgeDirection.BackRight);
                break;
            case Swim:
                Swimming(deltaTime, SwimSpeedAhead);
                break;
            case SwimIdle:
                Swimming(deltaTime, 0f);
                break;
            case Surface:
                // At rest at the top of deep water (WaterPhase.Float), exactly as the world feeds it
                _model.Update(deltaTime, 0f, grounded: true, swimming: true, floating: true);
                break;
            case Fly:
                Flying(deltaTime);
                break;
            case Climb:
                // Going up a rope, exactly as the world feeds it: supported, at the climb speed
                _model.Update(deltaTime, 0f, grounded: true, verticalVelocity: PlayerConfig.ClimbSpeed, climbing: true);
                break;
            case Ledge:
                // On a ledge, exactly as the world feeds it: supported, the hold's progress set above
                _model.Update(deltaTime, 0f, grounded: true);
                break;
            case Glide:
            case Parachute:
                // Sinking through the air, the open glider set above
                _model.Update(deltaTime, WalkSpeed, grounded: false, verticalVelocity: -GlideSink);
                break;
            case Ride:
            case FlyRide:
            case FlatRide:
                // Seated: the camera rides, so the body is fed no walk of its own
                _model.Update(deltaTime, 0f, grounded: true);
                break;
            case Land:
                Landing(deltaTime);
                break;
            case Punch:
            case HeavyPunch:
            case Slice:
            case SliceBack:
            case Cut:
            case BackCut:
            case Chop:
            case Axe:
            case AxeSplit:
            case Hammer:
            case Reap:
            case Cast:
            case SelfCast:
            case Hurt:
            case Equip:
                OneShot(deltaTime);
                break;
            case Throw:
                Throwing(deltaTime);
                break;
            case Use:
                if (EatingSeconds is { } seconds) Using(deltaTime, Drinks ? UsePose.Drink : UsePose.Eat, 0f, seconds);
                else Using(deltaTime, UsePose.Raise, UseHoldSeconds);
                break;
            case Bandage:
                Using(deltaTime, UsePose.Wrap, 0f, WrapSeconds, lands: true, rest: WrapAfterSeconds);
                break;
            case BandageAbort:
                Using(deltaTime, UsePose.Wrap, 0f, WrapSeconds * WrapAbortShare);
                break;
            case Bow:
                Using(deltaTime, UsePose.Bow, BowHoldSeconds);
                break;
            case Death:
                Dying(deltaTime);
                break;
            case Guard:
                Guarding(deltaTime, offhand: false);
                break;
            case ShieldGuard:
                Guarding(deltaTime, offhand: true);
                break;
            case Heavy:
                Heaving(deltaTime);
                break;
            case Whip:
            case WhipCancel:
                Lashing(deltaTime);
                break;
            case Channel:
            {
                // A held channeled spell as the game feeds it: the cast's gesture as it starts, the hold, the let-go
                var held = _clock % ChannelCycleSeconds < ChannelHoldSeconds;
                if (held && !_model.Channeling) _model.Cast();
                _model.Channeling = held;
                _model.Update(deltaTime, 0f);
                break;
            }
            case Book:
                // The book as a held right-click on a new thing raises it, and as letting go lowers it
                _model.Book.Holding = true;
                _model.Book.Scanning = _clock % BookCycleSeconds is >= BookScanFrom and < BookScanUntil;
                _model.Update(deltaTime, 0f);
                break;
            case Pour:
                // The pour as a held right-click feeds it: on for the hold, then let go, so it lowers, tips and rights
                _model.SetPour(_clock % PourCycleSeconds < PourHoldSeconds, PourTarget);
                _model.Update(deltaTime, 0f);
                break;
            case Tap:
                // The tap as a held right-click on the hole: the arm reaches the extractor to it, then lets go
                _model.SetTap(_clock % PourCycleSeconds < PourHoldSeconds, TapTarget);
                _model.Update(deltaTime, 0f);
                break;
            default:
                _model.Update(deltaTime, 0f);
                break;
        }

        SampleTrail();
        SampleLash(deltaTime);
    }

    // The guard as the world feeds it (PlayerGuard.RaiseProgress): up over the raise time, held, then lowered. The shield
    // guard carries the selected item in the left hand (HoldingOffhand, which the scene draws it by).
    private void Guarding(float dt, bool offhand)
    {
        var t = _clock % GuardCycleSeconds;
        var raise = t < GuardRaiseSeconds ? t / GuardRaiseSeconds : t < GuardRaiseSeconds + GuardHoldSeconds ? 1f : 0f;
        _model.SetGuard(raise, offhand, GuardRotation);
        _model.Update(dt, 0f);
    }

    // Feeds the trail the blade as this step posed it; a mode that swings no blade only lets it fade.
    private void SampleTrail()
    {
        if (TrailSampler is null) return;
        var blade = Matrix4x4.Identity;
        var owner = Matrix4x4.Identity;
        var swinging = SliceTrail.IsBladeSwing(_model) && TrailSampler(_model, out blade, out owner);
        Trail.Update(_clock, swinging, SliceTrail.SwingProgress(_model), _model.IsHitStopped, blade, owner);
    }

    // A jump loop: stand for a beat, launch, and let the model's own landing detection do the rest.
    private void Jumping(float dt, float speed, bool sprinting)
    {
        if (!_jumping)
        {
            _rest -= dt;
            _model.Update(dt, speed, sprinting);
            if (_rest <= 0f)
            {
                _jumping = true;
                _airTime = 0f;
            }
            return;
        }

        _airTime += dt;
        var vy = JumpSpeed - Gravity * _airTime;
        if (_airTime > 2f * JumpSpeed / Gravity)
        {
            // Touched down: one frame supported lets the model see the landing.
            _jumping = false;
            _rest = RestFor(RestBetweenPlays);
            _model.Update(dt, speed, sprinting, grounded: true, verticalVelocity: 0f);
            return;
        }
        _model.Update(dt, speed, sprinting, grounded: false, verticalVelocity: vy);
    }

    // A dodge as the physics drives it: stand for a beat, then the trigger and the slide's easing burst of speed
    // along the ground.
    private void Dodging(float dt, DodgeDirection direction)
    {
        if (!_jumping)
        {
            _rest -= dt;
            _model.Update(dt, 0f);
            if (_rest > 0f) return;
            _jumping = true;
            _airTime = 0f;
            _model.StartDodge(direction);
            return;
        }

        _airTime += dt;
        _model.Update(dt, DodgeRules.SpeedAt(_airTime / CombatConfig.DodgeSeconds));
        if (_airTime < CombatConfig.DodgeSeconds) return;
        _jumping = false;
        _rest = RestFor(RestBetweenPlays);
    }

    // The landing alone: a fall at the speed that hurts a little, then the ground.
    private void Landing(float dt)
    {
        if (!_jumping)
        {
            _rest -= dt;
            _model.Update(dt, 0f);
            if (_rest <= 0f)
            {
                _jumping = true;
                _airTime = 0f;
            }
            return;
        }

        _airTime += dt;
        if (_airTime < 0.25f)
        {
            _model.Update(dt, 0f, grounded: false, verticalVelocity: -LandingFallSpeed);
            return;
        }
        _jumping = false;
        _rest = RestFor(RestBetweenPlays + 0.6f);
        _model.Update(dt, 0f, grounded: true);
    }

    // Swimming: a stroke starts as soon as the last one is over, exactly as holding forward would in
    // the game (idle: the arms rest in front and only the floating bob shows).
    // Creative flight as the world feeds it: no walk speed, the whole speed as the flight speed, ramping
    // from a hover to the speed the legs are fully trailed at and back so one cycle shows the whole range
    // The ledge cycle's climb progress t seconds in, or null once it stands on top
    private static float? LedgeProgressAt(float t)
    {
        if ((t -= LedgeHangSeconds) < 0f) return 0f;
        if (t < LedgeHalfUpSeconds) return LedgeHalfway * t / LedgeHalfUpSeconds;
        if ((t -= LedgeHalfUpSeconds) < LedgeSlideSeconds) return LedgeHalfway * (1f - t / LedgeSlideSeconds);
        if ((t -= LedgeSlideSeconds) < LedgeHangSeconds) return 0f;
        if ((t -= LedgeHangSeconds) < LedgeClimbSeconds) return t / LedgeClimbSeconds;
        return null;
    }

    private void Flying(float dt)
    {
        var ramp = 0.5f * (1f - MathF.Cos(_clock / FlyCycleSeconds * MathF.Tau));
        _model.Update(dt, 0f, grounded: true, flying: true, flightSpeed: PlayerConfig.FlightFullSpeed * ramp);
    }

    private void Swimming(float dt, float speed)
    {
        if (speed > 0f && _model.SwimStrokeProgress >= 1f)
            _model.TriggerSwimStroke();
        _model.Update(dt, speed, grounded: true, swimming: true, swimForward: speed);
    }

    // Fires the mode's trigger, lets it play out and rests before firing again.
    private void OneShot(float dt)
    {
        if (_playing && !Busy())
        {
            _playing = false;
            _rest = RestFor(RestBetweenPlays);
        }

        if (!_playing)
        {
            _rest -= dt;
            if (_rest <= 0f)
            {
                Fire();
                _playing = true;
            }
        }

        _model.Update(dt, 0f);
    }

    private bool Busy() => Mode switch
    {
        Punch or HeavyPunch => _model.MineT < 1f,
        Slice or SliceBack => _model.IsSlicing,
        Cut or BackCut or Chop or Axe or AxeSplit or Hammer or Reap => _model.IsSwordSwinging,
        Cast or SelfCast => _model.IsCasting,
        Hurt => MathF.Abs(_model.Flinch) > 0.02f,
        Equip => MathF.Abs(_model.EquipLowering) > 0.02f,
        _ => false,
    };

    private void Fire()
    {
        switch (Mode)
        {
            case Punch when PickaxeGap is { } gap: _model.SwingPickaxe(gap); break;
            case Punch: _model.Punch(); break;
            case HeavyPunch: _model.Punch(1f); break;
            case Slice: _model.StartSlice(1); break;
            case SliceBack: _model.StartSlice(-1); break;
            case Cut: _model.StartSword(SwordSwing.Cut, SwordPace); break;
            case BackCut: _model.StartSword(SwordSwing.BackCut, SwordPace); break;
            case Chop: _model.StartSword(SwordSwing.Chop, SwordPace); break;
            case Axe: _model.StartAxeChop(PlayerModel.SwordDuration(SwordSwing.AxeChop)); break;
            case AxeSplit: _model.StartAxeSplit(); break;
            case Hammer: _model.StartHammerStrike(PlayerModel.SwordDuration(SwordSwing.HammerStrike)); break;
            case Reap: _model.StartSword(SwordSwing.ScytheReap); break;
            case Cast: _model.Cast(); break;
            case SelfCast: _model.Cast(onSelf: true); break;
            case Hurt: _model.Hurt(1f); break;
            case Equip: _model.NotifyEquip(); break;
        }
    }

    // A heavy blow as the attack loop drives it: the blade raised and held while it charges, then released to come down.
    private void Heaving(float dt)
    {
        _model.Update(dt, 0f);
        if (_model.IsChargingSword)
        {
            _throwTimer += dt;
            if (_throwTimer >= HeavyHoldSeconds) _model.ReleaseSwordCharge();
            return;
        }
        if (_model.IsSwordSwinging) return;
        _rest -= dt;
        if (_rest > 0f) return;
        _model.StartSwordCharge(SwordPace);
        _throwTimer = 0f;
        _rest = RestFor(RestBetweenPlays);
    }

    // How long the whip modes hold the button: to the full charge, or for a share of the wind-up
    private float WhipHeldSeconds => Mode == WhipCancel
        ? WhipCancelShare * (LashWhip?.WindupSeconds ?? WhipConfig.DefaultWindupSeconds)
        : LashWhip?.FullSeconds ?? WhipConfig.DefaultFullSeconds;

    // A whip as the attack button feeds it: raised, let go after its hold, and wound up again once it hangs still
    private void Lashing(float dt)
    {
        var whip = LashWhip;
        if (whip != null && _model.Whip.Phase == WhipPhase.Raised && _model.Whip.Seconds >= WhipHeldSeconds)
        {
            if (Mode == WhipCancel) _model.Whip.Lower();
            else _model.Whip.Lash(whip);
            _rest = RestFor(WhipDownSeconds);
        }
        else if (whip != null && _model.Whip.Phase != WhipPhase.Raised && (_rest -= dt) <= 0f)
        {
            _model.Whip.Raise(whip);
        }
        _model.Update(dt, 0f);
    }

    // Moves the lash on in the hand as this step posed it, cracked at its full range straight ahead
    private void SampleLash(float dt)
    {
        LashWhip = null;
        if (LashSampler is null || !LashSampler(_model, out var whip, out var hold)) return;
        LashWhip = whip;
        Lash.Update(dt, _model.Whip, whip, hold, hold.Eye + hold.Facing * whip.Range, null);
    }

    // A throw: charge up, hold the cocked arm, release.
    private void Throwing(float dt)
    {
        _model.Update(dt, 0f);
        if (_model.IsThrowing) return;

        if (!_throwCharging)
        {
            _rest -= dt;
            if (_rest > 0f) return;
            _model.StartThrowCharge();
            _throwCharging = true;
            _throwTimer = 0f;
            return;
        }

        _throwTimer += dt;
        _model.UpdateThrowCharge(MathUtils.Clamp01(_throwTimer / ThrowChargeSeconds));
        if (_throwTimer >= ThrowChargeSeconds + ThrowHoldSeconds)
        {
            _model.ReleaseThrow(1f);
            _throwCharging = false;
            _rest = RestFor(RestBetweenPlays);
        }
    }

    // A timed use: raise the held item over the use time, hold the pose a beat, let it down. A wrap runs on the
    // bandage's whole use time whatever share of it is played; lands ends it as a use that took effect.
    private void Using(float dt, UsePose pose, float holdSeconds, float duration = UseChargeSeconds, bool lands = false,
        float rest = RestBetweenPlays)
    {
        _model.Update(dt, 0f);
        if (!_useCharging)
        {
            _rest -= dt;
            if (_rest > 0f) return;
            _model.StartUseCharge(pose, itemId: WrapItemId);
            _useCharging = true;
            _useTimer = 0f;
            return;
        }

        _useTimer += dt;
        if (_useTimer <= duration)
        {
            _model.UpdateUseCharge(MathUtils.Clamp01(_useTimer / (pose == UsePose.Wrap ? WrapSeconds : duration)));
            return;
        }
        if (_useTimer <= duration + holdSeconds)
        {
            _model.UpdateUseCharge(1f);
            return;
        }
        if (lands) _model.CompleteUseCharge();
        else _model.CancelUseCharge();
        _useCharging = false;
        _rest = RestFor(rest);
    }

    // A death: the body falls over, stays down, then stands back up and starts again.
    private void Dying(float dt)
    {
        _model.Update(dt, 0f);
        _deathTimer += dt;
        var total = DeathFallSeconds + DeathHoldSeconds;
        // Replaying: stand back up after the hold and start over; otherwise stay down.
        if (Replay && _deathTimer >= total + RestBetweenPlays) _deathTimer = 0f;
        _model.DeathFall = Replay && _deathTimer >= total ? 0f : MathUtils.Clamp01(_deathTimer / DeathFallSeconds);
    }
}
