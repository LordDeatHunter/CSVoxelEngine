using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The critters that dart away, four species of one habit: the <b>mouse</b> of the grasslands and woods, the
/// <b>lizard</b> of the desert and savanna days, the <b>grasshopper</b> of the steppe (it moves in leaps) and
/// the <b>jerboa</b> of the desert nights (a hopper too). One strolls about until somebody a hit could hurt comes
/// within its <see cref="SkittishTuning.RangeBlocks"/>; then it bolts straight away from them, veering a little, at
/// <see cref="SkittishTuning.DartFactor"/> times its walk for <see cref="WildlifeConfig.SkittishFleeSeconds"/>, and
/// keeps bolting while they keep near; one whose food (<see cref="EntityType.Tame"/>) somebody holds out watches them and
/// comes up to them instead (<see cref="Animal.FoodMood"/>). A <b>hopper</b> (<see cref="Hops"/>) never walks: on the ground it stands
/// still, and it moves only in leaps (<see cref="Locomote"/>), its walk clip played once per leap. A client reads
/// the dash, and a hopper's leap, from the mirrored velocity. Main thread only.
/// </summary>
public sealed class SkittishCritter(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, TuningOf(kind).WalkSpeed, spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string MouseName = "mouse";

    /// <inheritdoc cref="MouseName" />
    public const string LizardName = "lizard";

    /// <inheritdoc cref="MouseName" />
    public const string GrasshopperName = "grasshopper";

    /// <inheritdoc cref="MouseName" />
    public const string JerboaName = "jerboa";

    private readonly SkittishTuning _tuning = TuningOf(kind);
    private float _fleeSeconds;
    private float _veer;
    private float _hopRest;
    private float _hopAirSeconds;
    private Vector3 _hopFrom;
    private float _hopAlong;
    private bool _hopping;
    private bool _hopBlocked;
    private bool _wasLeaping;

    /// <summary>The numbers of <paramref name="kind"/> (<see cref="WildlifeConfig"/>).</summary>
    public static SkittishTuning TuningOf(WildlifeKind kind) => kind switch
    {
        WildlifeKind.Mouse => WildlifeConfig.MouseTuning,
        WildlifeKind.Lizard => WildlifeConfig.LizardTuning,
        WildlifeKind.Grasshopper => WildlifeConfig.GrasshopperTuning,
        WildlifeKind.Jerboa => WildlifeConfig.JerboaTuning,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a skittish critter"),
    };

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it is bolting from somebody right now.</summary>
    public bool IsFleeing => _fleeSeconds > 0f;

    /// <summary>Whether the species moves only in leaps (<see cref="SkittishTuning.HopSpeed"/>).</summary>
    public bool Hops => _tuning.HopSpeed > 0f;

    // A hopper's move clip is one leap: it plays while the body flies along, once over the leap's air time whatever
    // the speed, and on the ground (where a hopper has no speed along) the idle shows
    /// <inheritdoc />
    protected override float LocomotionSpeed
    {
        get
        {
            if (!Hops) return base.LocomotionSpeed;
            if (!IsLeaping) return 0f;
            var clip = Animation.Find(EntityAnimator.WalkClip);
            return clip == null ? base.LocomotionSpeed : _tuning.WalkSpeed * clip.Length / AirSeconds(_tuning.HopSpeed);
        }
    }

    private bool IsLeaping
    {
        get
        {
            var velocity = Velocity;
            return velocity.X * velocity.X + velocity.Z * velocity.Z
                   > EntityAnimator.MovingSpeedThreshold * EntityAnimator.MovingSpeedThreshold;
        }
    }

    // How long a take-off at this upward speed stays in the air over level ground
    private static float AirSeconds(float lift) => 2f * lift / BodyMotion.Gravity;

    /// <inheritdoc />
    protected override float DrawnHeight => _tuning.Height;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => _tuning.HalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => _tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => _tuning.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor =>
        IsFleeing ? _tuning.DartFactor : IsHurryingHome ? TamedRunFactor : 1f;

    // A wander move is a fraction of a walk (MobWanderSpeedFactor), which the errands and the way home of a pet are not
    private float TamedRunFactor => _tuning.DartFactor / MobConfig.MobWanderSpeedFactor;

    /// <inheritdoc />
    protected override bool FacesTarget => FoodMood is FoodMood.Wary or FoodMood.Hungry;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        IsFleeing || NearestThreatSquared(targets) <= _tuning.RangeBlocks * _tuning.RangeBlocks || IsCalledByFood(targets);

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune && !IsLuredBy(target);

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "SkittishCritter");

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _fleeSeconds = MathF.Max(0f, _fleeSeconds - scaledDelta);

    // Near enough it bolts (a new flight picks its own veer); bolting, it runs straight away from them
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        // Its food held out, or in its belly a moment ago, calls the flight off
        if (IsLuredBy(target))
        {
            _fleeSeconds = 0f;
            return HeedFood(dist, toward);
        }

        if (dist <= _tuning.RangeBlocks || IsBolting)
        {
            if (!IsFleeing)
            {
                _veer = (Random.Shared.NextSingle() * 2f - 1f) * WildlifeConfig.SkittishVeerDegrees * (MathF.PI / 180f);
                // A hopper resting from a stroll's leap does not sit the fright out
                _hopRest = MathF.Min(_hopRest, WildlifeConfig.SkittishHopFleeRestSeconds);
            }
            _fleeSeconds = WildlifeConfig.SkittishFleeSeconds;
        }

        return IsFleeing ? AwayFrom(toward, _veer) : Vector3.Zero;
    }

    /// <summary>
    /// A walker walks. A hopper stands still on the ground and covers ground only in the air: wanting to move, and
    /// rested from its last leap, it takes off toward <paramref name="move"/> (<see cref="TakeOff"/>), flies the arc
    /// and stops dead where it lands. Afloat, or falling by no leap of its own, it moves like any walker.
    /// </summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (!Hops)
        {
            base.Locomote(move, target, wander, deltaTime, chunks);
            return;
        }

        _hopRest = MathF.Max(0f, _hopRest - deltaTime);
        if (IsGrounded && !IsDying && _hopRest <= 0f && move != Vector3.Zero) TakeOff(move, chunks);
        NoteLeap();
        base.Locomote(IsGrounded || _hopping ? Vector3.Zero : move, target, wander, deltaTime, chunks);
        if (!_hopping) return;

        _hopAirSeconds += deltaTime;
        if (IsGrounded) Land();
        // A leap that ended in water never lands: it is over once it has outlasted any arc
        else if (_hopAirSeconds > 2f * AirSeconds(_tuning.JumpSpeed)) _hopping = false;
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        if (Hops) NoteLeap();
        base.AnimateMirror(deltaTime);
    }

    // Each leap plays the move clip from its take-off frame, on a client's mirror as here
    private void NoteLeap()
    {
        var leaping = IsLeaping;
        if (leaping && !_wasLeaping) Animation.RestartMove();
        _wasLeaping = leaping;
    }

    // One leap toward `move`: up at the hop speed (the jump speed when the last leap got nowhere, so a step is no
    // wall to it) and along at the walk or dart speed. Never off a ledge the landing lies beyond.
    private void TakeOff(Vector3 move, ChunkManager chunks)
    {
        var lift = _hopBlocked ? _tuning.JumpSpeed : _tuning.HopSpeed;
        var along = new Vector3(move.X, 0f, move.Z) * (WalkSpeed * GroundSpeedFactor * MoveFactor);
        var reach = along.Length() * AirSeconds(lift);
        if (reach < 1e-3f) return;
        if (IsLedgeAhead(along / along.Length(), BodyHalfWidth + reach, chunks, null)) return;

        SetVelocity(new Vector3(along.X, lift, along.Z));
        IsGrounded = false;
        _hopping = true;
        _hopAirSeconds = 0f;
        _hopFrom = Position;
        _hopAlong = along.Length();
    }

    // It stops where it lands, and rests before the next leap: a moment in a flight, a good while in a stroll
    private void Land()
    {
        _hopping = false;
        var covered = new Vector2(Position.X - _hopFrom.X, Position.Z - _hopFrom.Z).Length();
        var meant = _hopAlong * _hopAirSeconds;
        _hopBlocked = !_hopBlocked && covered < meant * WildlifeConfig.SkittishHopBlockedFraction;
        SetVelocity(new Vector3(0f, Velocity.Y, 0f));
        _hopRest = IsFleeing
            ? WildlifeConfig.SkittishHopFleeRestSeconds
            : Roll(WildlifeConfig.SkittishHopRestMinSeconds, WildlifeConfig.SkittishHopRestMaxSeconds);
    }
}
