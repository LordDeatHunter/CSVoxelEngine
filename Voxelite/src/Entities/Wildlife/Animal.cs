using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Milking;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Networking;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// An animal of the wild (<see cref="Deer"/>, <see cref="Boar"/>, the flying <see cref="FlyingAnimal"/>s): a
/// <see cref="RealmMob"/> that is not hostile by nature. Each frame it either heeds the players near it
/// (<see cref="Heeds"/>: it flees, watches or attacks) or goes about its wandering, where its species' idle
/// habit plays (<see cref="IdleTick"/>: grazing, rooting). A walker with a run clip switches its gait by its
/// speed (<see cref="ChooseGait"/>), on a client's mirror as on the server, and breaks off an idle clip when it
/// starts to run. An attack lands through one shape for every species (<see cref="TryTakeStrike"/>,
/// <see cref="StrikeReaches"/>), which the manager bills. Its counted action clips
/// (<see cref="RealmMob.StartAttack(int)"/>) reach the clients through the attack count like any realm mob's,
/// and what a mirror cannot tell from the velocity rides its <see cref="Posture"/>. A species whose model authors
/// a <see cref="SleepClip"/> sleeps through the night (<see cref="TickSleep"/>, <see cref="AnimalSleep"/>): asleep
/// it lies still in that clip, heeds nobody and wakes with the morning, to a blow or to somebody too close.
/// Main thread only.
/// </summary>
public abstract class Animal : RealmMob
{
    /// <summary>The bit of the wire posture (<see cref="NetPosture"/>) that says a species that sleeps is asleep.</summary>
    public const byte AsleepBit = 0x80;

    /// <summary>The bit of the wire posture that says a species that can be tamed pleads for the food it is shown
    /// (<see cref="FoodTrust.IsPleading"/>).</summary>
    public const byte PleadingBit = 0x40;

    private readonly AnimalSleep? _sleep;
    private readonly FoodTrust? _trust;
    private bool _running;
    private string _standing = EntityAnimator.IdleClip;

    /// <param name="moveSpeed">The speed its walk (or fly) clip is authored at.</param>
    /// <param name="flight">Makes the species a flyer; null walks.</param>
    protected Animal(EntityType type, Vector3 position, float moveSpeed, bool spawnIn, FlightTuning? flight = null)
        : base(type, position, moveSpeed, spawnIn, flight)
    {
        if (type.Milk != null) Milk = new MilkStore(type.Milk);
        // One that eats only once it is worn out is neither wary of food nor won over by the sight of it
        if (type.Tame is { OnlyWornOut: false }) _trust = new FoodTrust(type.Tame);
        // The dinosaurs live where no sun ever sets and never sleep by the hour (a T-rex slumbers by rules of its own)
        if (Animation.HasClip(SleepClip) && !type.IsDinosaur)
            _sleep = new AnimalSleep(Roll(WildlifeConfig.SleepNightFactorMin, WildlifeConfig.SleepNightFactorMax));
    }

    /// <summary>Whether the animal sleeps right now: it lies in its <see cref="SleepClip"/> and heeds nobody.</summary>
    public bool IsAsleep => _sleep is { IsAsleep: true };

    /// <summary>Whether the night is deep enough that the animal wants to sleep (a flyer then comes down).</summary>
    public bool IsDrowsy => _sleep is { IsDrowsy: true };

    /// <summary>Whether the animal wants to rest by day right now (<see cref="Nap"/>).</summary>
    public bool IsNapping => _sleep is { IsNapping: true };

    /// <summary>Lies the animal down to rest for <paramref name="seconds"/> by day, in its <see cref="SleepClip"/> and
    /// on the rules of its sleep (<see cref="AnimalSleep.Nap"/>): it stops, settles and gets up when the time is out,
    /// to a blow or to somebody too close. Nothing for a species that does not sleep.</summary>
    public void Nap(float seconds) => _sleep?.Nap(seconds);

    /// <summary>Whether the animal could sleep as it is: standing still on the ground with no clip to finish, and
    /// whatever calm its species adds (not fleeing, not angry, sitting on its perch).</summary>
    protected virtual bool RestsEasy =>
        IsGrounded && !Animation.IsActionPlaying && StandsStill;

    private float HorizontalSpeedSquared => new Vector2(Velocity.X, Velocity.Z).LengthSquared();

    private bool StandsStill =>
        HorizontalSpeedSquared <= EntityAnimator.MovingSpeedThreshold * EntityAnimator.MovingSpeedThreshold;

    /// <summary>
    /// One frame of its sleep at <paramref name="night"/> (<c>DayCycle.NightFactor</c>, 0..1), before the
    /// manager asks whom it heeds: drowsy, at ease (<see cref="RestsEasy"/>) and with nobody close it lies down;
    /// it gets up with the morning, when its ease ends, or when a target a hit could hurt comes within
    /// <see cref="WildlifeConfig.SleepWakeRangeBlocks"/> (a sneaking one only at
    /// <see cref="WildlifeConfig.SleepSneakWakeFactor"/> of it). A pet told to follow gets up once its owner is out of
    /// reach. Nothing for a species that does not sleep.
    /// </summary>
    public void TickSleep(float night, IReadOnlyList<IMobTarget> targets, float deltaTime)
    {
        if (_sleep == null) return;
        var called = Bond is { } bond && PetFollow.Goal(this, PetFollow.OwnerOf(bond, Position, targets)) != null;
        if (_sleep.Tick(night, RestsEasy && !called && !IsDying && FoodMood == FoodMood.None, IsDisturbedBy(targets), deltaTime)) ApplyRest();
    }

    /// <summary>The looping clip a tamed animal of a kind with a pose of its own stays in (a mouse up on its hind legs,
    /// begging); a kind without one lies in its <see cref="SleepClip"/>.</summary>
    public const string StayClip = "stay";

    /// <summary>The clip it settles into where it was told to stay, null for a kind that just stands (or perches).</summary>
    protected virtual string? StayPose =>
        Animation.HasClip(StayClip) ? StayClip : Animation.HasClip(SleepClip) ? SleepClip : null;

    // Told to stay, with nobody on its back or at its udder
    private bool WantsToSettle => Bond is { Staying: true, Ridden: false } && !IsBeingMilked && !IsDying && StayPose != null;

    // The clip it lies or sits still in right now, null while it is up
    private string? RestingClip =>
        IsAsleep ? SleepClip
        : Bond is { Settled: true } ? StayPose
        : _trust is { IsPleading: true } && Animation.HasClip(StayClip) ? StayClip
        : null;

    /// <summary>
    /// One frame of a tamed animal's staying: standing still on the ground it settles into its <see cref="StayPose"/>
    /// (whatever it was grazing at is dropped), and it is on its feet again when it is told to follow, somebody gets on or
    /// milks it, or something moves it (a shove, a step out of a fire, the ground gone from under it). Authoritative side.
    /// </summary>
    public void TickStay()
    {
        if (Bond is not { } bond) return;
        var settled = WantsToSettle && IsGrounded
                      && (bond.Settled
                          ? HorizontalSpeedSquared <= TamingConfig.StayRiseSpeed * TamingConfig.StayRiseSpeed
                          : StandsStill && (!Animation.IsActionPlaying || IdleActionPlaying));
        if (settled == bond.Settled) return;
        bond.Settled = settled;
        ApplyRest();
    }

    // Somebody rides it off: up at once, on whichever side carries it
    private void StandUp()
    {
        WakeUp();
        if (Bond is not { Settled: true } bond) return;
        bond.Settled = false;
        ApplyRest();
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) WakeUp();
        // A blow sours a wild one on the food it is shown, and ends the calm a feeding bought
        if (amount <= 0 || IsTamed) return;
        _souredSeconds = TamingConfig.ProvokedSeconds;
        _fedCalmSeconds = 0f;
    }

    /// <summary>The rig part a mount's saddle is modeled as (under its torso): drawn only while it wears one. Its part at
    /// each further seat is its own, <see cref="SaddlePartOf"/>.</summary>
    public const string SaddlePart = "saddle";

    /// <summary>The rig part of the saddle at seat <paramref name="seat"/>: <see cref="SaddlePart"/> for the front, then
    /// <c>saddle2</c>, <c>saddle3</c> and on.</summary>
    public static string SaddlePartOf(int seat) => seat == 0 ? SaddlePart : SaddlePart + (seat + 1);

    /// <summary>The rig part the chests a mount carries are modeled as (<see cref="MountSpec.Chests"/>), drawn only while it
    /// does.</summary>
    public const string ChestsPart = "chests";

    private float _fedCalmSeconds;
    private float _souredSeconds;

    /// <summary>What taming made of it (owner, saddle, stay, rider), or null while it is wild (<see cref="Taming.Taming"/>).</summary>
    public TameBond? Bond { get; private set; }

    /// <summary>Whether a player tamed it.</summary>
    public bool IsTamed => Bond != null;

    /// <summary>Whether nothing can hurt it: a tamed companion (<see cref="TameSpec.Companion"/>). It counts as ambient
    /// (<see cref="IsAmbient"/>), so no blow, missile, spell, trap or hazard finds it, but the crosshair still names it.</summary>
    public bool IsUndying => IsTamed && Type.Tame is { Companion: true };

    /// <inheritdoc />
    public override bool IsAmbient => base.IsAmbient || IsUndying;

    /// <inheritdoc />
    public override bool IsLabeledUnharmed => IsUndying;

    /// <inheritdoc />
    protected override bool ShedsEffects => IsUndying;

    /// <inheritdoc />
    public override void Slay()
    {
        if (!IsUndying) base.Slay();
    }

    /// <summary>Whether it wears a saddle.</summary>
    public bool IsSaddled => Bond is { Saddled: true };

    /// <summary>Whether somebody rides it: it is nobody's target, never shoved, never parked, and its own AI rests.</summary>
    public bool IsRidden => Bond is { Ridden: true };

    /// <summary>Whether somebody sits in its front seat and steers it: that rider moves it (<see cref="Carry"/>). A mount
    /// with only a rider behind stands where it was left.</summary>
    public bool IsDriven => Bond is { Driven: true };

    /// <summary>A mount's stamina (<see cref="MountStamina"/>), null for a kind that carries nobody.</summary>
    public MountStamina? Stamina => _stamina ??= Type.Mount is { } mount ? new MountStamina(mount.Stamina) : null;

    private MountStamina? _stamina;

    /// <inheritdoc />
    public override bool IsKept => Bond != null;

    // A wild one keeps out whatever it is after (a perch, a worm); a kept one follows its owner anywhere
    /// <inheritdoc />
    protected override bool StaysOutdoors(bool chasing) => !IsKept;

    /// <summary>Whether it was fed a moment ago, which calms a wild one (a dragonfly does not bite the feeding hand).</summary>
    public bool IsFedCalm => _fedCalmSeconds > 0f;

    /// <summary>Whether a wild one of a kind that eats from no hand (<see cref="TameSpec.OnlyWornOut"/>) lies worn out and
    /// takes its food now, on either side of the wire. False by default.</summary>
    public virtual bool IsWornOut => false;

    /// <summary>Whether it was hurt lately, which makes a wild one deaf to the food it is shown (it is no lure then).</summary>
    public bool IsSoured => _souredSeconds > 0f;

    /// <summary>How a wild one stands toward the player whose food it sees (<see cref="FoodTrust"/>); one fed a moment ago
    /// is past being wary. None for a tamed or a soured one (<see cref="IsSoured"/>). Authoritative side.</summary>
    public FoodMood FoodMood =>
        _trust == null || IsTamed || IsSoured ? FoodMood.None : IsFedCalm ? FoodMood.Hungry : _trust.Mood;

    /// <summary>From how far off it minds its food in a player's hand, in blocks.</summary>
    public virtual float LureRange => TamingConfig.LureRangeBlocks;

    /// <summary>
    /// Whether <paramref name="target"/> wins it over with food for now: it is wary of them or hungry for what they hold
    /// (<see cref="FoodMood"/>), or was fed a moment ago, and it was not hurt lately (<see cref="IsSoured"/>). It then neither
    /// flees nor attacks them: a walker does what <see cref="HeedFood"/> says, a dragonfly hovers.
    /// </summary>
    public bool IsLuredBy(IMobTarget target) =>
        !IsSoured && (IsFedCalm || (FoodMood is FoodMood.Wary or FoodMood.Hungry && ReferenceEquals(_trust!.Focus, target)));

    /// <summary>Whether somebody's food, or the scare whoever held it gave it, is on its mind: a player no hit can hurt
    /// included.</summary>
    protected bool IsCalledByFood(IReadOnlyList<IMobTarget> targets) => FoodTargetIn(targets) >= 0;

    /// <summary>Where the player its <see cref="FoodMood"/> is about stands among <paramref name="targets"/>, or -1: it
    /// minds them however near somebody else stands.</summary>
    public int FoodTargetIn(IReadOnlyList<IMobTarget> targets) =>
        FoodMood == FoodMood.None ? -1 : _trust!.FocusIn(targets);

    /// <summary>Whether it runs from somebody who came at it too fast (<see cref="FoodMood.Spooked"/>); far enough off it
    /// stops and watches them.</summary>
    protected bool IsBolting => FoodMood == FoodMood.Spooked && !_trust!.IsFarOff;

    /// <inheritdoc />
    protected override bool FacesTarget => !IsBolting;

    /// <summary>
    /// One frame of its trust in whoever holds out its food, before the manager asks whom it heeds. Returns whether it was
    /// spooked just now. Authoritative side.
    /// </summary>
    public bool TickFood(IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks)
    {
        if (_trust == null) return false;
        var before = _trust.Mood;
        var resting = RestingClip;
        if (IsTamed || IsAsleep || IsDying || IsSoured) _trust.Reset();
        else _trust.Tick(this, targets, deltaTime, chunks);
        if (RestingClip != resting) ApplyRest();
        if (_trust.Mood != before) OnFoodMood(_trust.Mood);
        if (_trust.TakePlea()) Plead();
        return _trust.Mood == FoodMood.Spooked && before != FoodMood.Spooked;
    }

    /// <summary>Called when its trust in whoever holds out its food takes another stage, to drop what it was doing (a bite)
    /// or start what the stage looks like. Nothing by default.</summary>
    protected virtual void OnFoodMood(FoodMood mood)
    {
    }

    /// <summary>Called now and then while it waits before the food, for a kind without a begging pose
    /// (<see cref="StayClip"/>) to ask for it with a habit it has. Nothing by default.</summary>
    protected virtual void Plead()
    {
    }

    /// <summary>A lured walker's move: none while it is wary, then up to the food (<see cref="LureMove"/>).</summary>
    protected Vector3 HeedFood(float dist, Vector3 toward) =>
        FoodMood == FoodMood.Wary ? Vector3.Zero : LureMove(dist, toward);

    /// <summary>A hungry walker's move: up to the food (<paramref name="toward"/> it, <paramref name="dist"/> blocks
    /// off), stopping an arm's length short of whoever holds it.</summary>
    protected Vector3 LureMove(float dist, Vector3 toward) => dist > LureStop ? toward : Vector3.Zero;

    /// <summary>How near the holder a hungry walker stops, in blocks: a little further once it waits there, so it does not
    /// follow every shuffle.</summary>
    internal float LureStop =>
        TamingConfig.LureStopBlocks + BodyHalfWidth + (_trust is { IsPleading: true } ? TamingConfig.LureSlackBlocks : 0f);

    /// <summary>The move straight away from somebody <paramref name="toward"/> it, turned by <paramref name="veer"/>
    /// radians.</summary>
    protected static Vector3 AwayFrom(Vector3 toward, float veer = 0f)
    {
        var (sin, cos) = MathF.SinCos(veer);
        return new Vector3(-(toward.X * cos - toward.Z * sin), 0f, -(toward.X * sin + toward.Z * cos));
    }

    /// <summary>
    /// Somebody standing at <paramref name="from"/> wronged it: a blow, or hands on a wild one's udder. It wakes, turns
    /// away from the food it is shown for a while (<see cref="IsSoured"/>) and answers in its kind's own way
    /// (<see cref="OnWronged"/>: a grazer bolts, a buffalo charges them). A tamed one takes it. Authoritative side.
    /// </summary>
    public void Resent(Vector3 from)
    {
        if (IsTamed || IsDying) return;
        WakeUp();
        _souredSeconds = TamingConfig.ProvokedSeconds;
        _fedCalmSeconds = 0f;
        OnWronged(from);
    }

    /// <summary>How a wild one answers a wrong done by somebody at <paramref name="from"/> (<see cref="Resent"/>). Nothing
    /// by default.</summary>
    protected virtual void OnWronged(Vector3 from)
    {
    }

    /// <summary>Whoever of <paramref name="targets"/> stands nearest to <paramref name="from"/> (who a wrong came
    /// from), or null when there is nobody.</summary>
    internal static IMobTarget? NearestTo(IReadOnlyList<IMobTarget> targets, Vector3 from)
    {
        IMobTarget? nearest = null;
        var best = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var distance = Vector3.DistanceSquared(targets[i].Eye, from);
            if (distance >= best) continue;
            best = distance;
            nearest = targets[i];
        }
        return nearest;
    }

    /// <summary>The one it is after whoever else is nearer (who wronged a buffalo), or null to take whom the shared notice
    /// rule picks.</summary>
    public virtual IMobTarget? Quarry => null;

    /// <summary>Whether it follows its owner from so far back that it runs to catch up (<see cref="PetFollow"/>).</summary>
    protected bool IsHurryingHome => Bond is { Following: true, Hurrying: true };

    /// <summary>Its food lying on the ground that a wild one is on its way to (<see cref="GroundBait"/>), null for none.</summary>
    public ItemDrop? Bait { get; set; }

    /// <summary>The milk it has left, null for a kind that gives none.</summary>
    public MilkStore? Milk { get; }

    /// <summary>Whether it stands still for somebody milking it: it neither strolls nor lies down meanwhile.</summary>
    public bool IsBeingMilked => Milk is { IsDrawn: true };

    /// <summary>Where its teats are in the world as it stands (<see cref="MilkSpec.Udder"/>).</summary>
    public Vector3 UdderPoint(float across = 0f)
    {
        var at = (Milk?.Spec.Udder ?? Vector3.Zero) * BodyScale;
        var right = new Vector3(-Forward.Z, 0f, Forward.X);
        return Position + new Vector3(0f, at.Y - BodyHalfHeight, 0f) + right * (at.X + across) - Forward * at.Z;
    }

    /// <summary>Starts the calm a feeding buys a wild animal (<see cref="TamingConfig.FedCalmSeconds"/>).</summary>
    public void NoteFed() => _fedCalmSeconds = TamingConfig.FedCalmSeconds;

    /// <summary>Counts the calm and the grudge down; the manager calls it once a frame for each animal.</summary>
    public void TickBond(float deltaTime)
    {
        _fedCalmSeconds = MathF.Max(0f, _fedCalmSeconds - deltaTime);
        _souredSeconds = MathF.Max(0f, _souredSeconds - deltaTime);
        // Nobody steering it, it gets its breath back as if standing (a driven mount's is its rider's side's to tick)
        if (!IsDriven) Stamina?.Tick(deltaTime, MountEffort.Resting);
        Milk?.Refill(deltaTime);
    }

    /// <summary>Tames it to the player keyed <paramref name="owner"/> (<see cref="TameBond.Owner"/>): from now on it heeds
    /// no player as prey or threat, stays where it is until told to follow and is kept (<see cref="Mob.IsKept"/>).</summary>
    public void Tame(string owner)
    {
        Bond = new TameBond(owner);
        _souredSeconds = 0f;
        OnTamed();
    }

    /// <summary>Called once it is tamed, to drop whatever wild state it was in (a flight, an attack). Nothing by default.</summary>
    protected virtual void OnTamed()
    {
    }

    /// <summary>Puts back the bond a save recorded.</summary>
    internal void RestoreBond(string owner, int saddles, bool staying, ChestState? chests = null) =>
        Bond = new TameBond(owner)
        {
            Saddles = Math.Min(saddles, Type.Mount?.SeatCount ?? 0), Staying = staying, Chests = chests,
        };

    /// <summary>A client's mirror takes the server's bond (<see cref="NetBond"/>: flags 0 while wild): its owner,
    /// saddles and riders, and the stamina of a mount this client does not ride in front (that one it ticks itself).</summary>
    public void MirrorBond(in NetBond net)
    {
        var resting = RestingClip;
        if ((net.Flags & TameBond.TamedBit) == 0)
        {
            Bond = null;
            if (RestingClip != resting) ApplyRest();
            return;
        }
        (Bond ??= new TameBond("")).Mirror(net);
        // The one this side rides is up, whatever a late snapshot says
        if (IsCarriedHere) Bond.Settled = false;
        if (RestingClip != resting) ApplyRest();
        Milk?.Restore(net.Milk * Milk.Spec.CapacityMl);
        if (!IsCarriedHere) Stamina?.Mirror(net.Stamina, (net.Flags & TameBond.ExhaustedBit) != 0);
    }

    /// <summary>Where the ride on it that is out over the open void began, for a mount that never lands
    /// (<see cref="MountSpec.Glides"/>); null once its riders got off onto ground.</summary>
    public RideStart? RideStart { get; set; }

    /// <summary>The point it heads for while <paramref name="owner"/> (null: not in play) is who it may follow
    /// (<see cref="PetFollow.Goal"/>).</summary>
    public virtual Vector3? FollowGoal(IMobTarget? owner) => PetFollow.Goal(this, owner);

    /// <summary>A free place for its body center near the player whose feet are at <paramref name="feet"/>, at least
    /// <paramref name="distance"/> blocks off, the unit direction <paramref name="toward"/> first, or null for none: on the
    /// ground by default.</summary>
    public virtual Vector3? PlaceBeside(Vector3 feet, Vector3 toward, float distance, ChunkManager chunks) =>
        StandingSpot.TryFind(feet, distance, toward, HalfExtents, chunks, out var spot) ? spot : null;

    /// <summary>Puts it at <paramref name="center"/> at once, at rest (a tamed animal summoned by its owner).</summary>
    public virtual void TeleportTo(Vector3 center)
    {
        Position = center;
        SetVelocity(Vector3.Zero);
    }

    /// <summary>A blow it shrugs off (a player's, on a tamed animal): a jolt of its body, no harm and no grudge.</summary>
    public void Flinch() => KickBody(2f);

    /// <inheritdoc />
    public override Vector3? AimPointFrom(Vector3 from) =>
        IsRidden ? null : BodyBoxes.IsEmpty ? base.AimPointFrom(from) : BoxesNow.Nearest(from);

    /// <summary>The boxes of a body too long or wide for one (<see cref="BodyPart"/>); empty, the default, is the collision
    /// box alone.</summary>
    protected virtual ReadOnlySpan<BodyPart> BodyBoxes => default;

    private BodyParts BoxesNow => new(BodyBoxes, Feet, Facing, BodyScale);

    /// <inheritdoc />
    public override bool OverlapsBox(Vector3 center, float halfExtent) =>
        BodyBoxes.IsEmpty ? base.OverlapsBox(center, halfExtent) : BoxesNow.Overlap(center, halfExtent);

    /// <inheritdoc />
    public override bool RayMeetsBody(Vector3 origin, Vector3 direction, float range, float margin, out float t) =>
        BodyBoxes.IsEmpty
            ? base.RayMeetsBody(origin, direction, range, margin, out t)
            : BoxesNow.RayMeets(origin, direction, range, margin, out t);

    /// <inheritdoc />
    public override int AimPoints(Vector3 from, Vector3 direction, Span<Vector3> into) =>
        BodyBoxes.IsEmpty || IsRidden ? base.AimPoints(from, direction, into) : BoxesNow.AimPoints(from, direction, into);

    /// <inheritdoc />
    public override Vector3 PartAt(Vector3 point) => BodyBoxes.IsEmpty ? base.PartAt(point) : BoxesNow.Nearest(point);

    /// <summary>Mends <paramref name="hp"/> health, up to its pool.</summary>
    public void Mend(int hp) => Health = Math.Min(MaxHealth, Health + Math.Max(0, hp));

    /// <summary>Its rider's motion put it at <paramref name="center"/>, moving with <paramref name="velocity"/>,
    /// facing <paramref name="facing"/>, on the ground or not: it takes that pose and its gait follows. Its clocks and
    /// clips advance once a frame in <see cref="TickRidden"/>, however often its rider moves it.</summary>
    public void Carry(Vector3 center, Vector3 velocity, float facing, bool grounded)
    {
        StandUp();
        TakeCarriedPose(center, velocity, facing, grounded);
        ChooseGait();
        OnCarried(grounded);
    }

    /// <summary>Whether this side's own player rides it, so this side moves it (<see cref="Player.Riding.RideSession"/>):
    /// a client's mirror then stops gliding toward the server's snapshots.</summary>
    public bool IsCarriedHere { get; set; }

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
        // Its rider holds it: no shove, no knockback
        if (!IsRidden) base.Shove(direction, speed);
    }

    /// <summary>A walker's <paramref name="move"/> of this frame made along its nose, so it never slides sideways or
    /// backward: its facing comes round to where it was just turned at no more than <see cref="NoseTurnRate"/> (and not at
    /// all in the air, with nothing to turn on), and it walks the way it then points, slower the further it still has to
    /// turn. <see cref="KeepNose"/> ends the frame.</summary>
    protected Vector3 NoseFirst(Vector3 move, float deltaTime)
    {
        if (_nose is { } nose)
        {
            var turn = IsAirborne ? 0f : NoseTurnRate * deltaTime;
            Facing = nose + Math.Clamp(MathF.IEEERemainder(Facing - nose, MathF.Tau), -turn, turn);
        }
        var length = move.Length();
        if (length < 1e-4f) return Vector3.Zero;
        return Forward * MathF.Max(SlowestTurnShare, Vector3.Dot(move, Forward) / length) * length;
    }

    /// <summary>Remembers the facing the frame ended with (a detour round harm turns it too) for the next
    /// <see cref="NoseFirst"/>.</summary>
    protected void KeepNose() => _nose = Facing;

    private float? _nose;

    private const float SlowestTurnShare = 0.3f;

    /// <summary>How fast <see cref="NoseFirst"/> lets it come round, in radians a second: well under what the walk's velocity
    /// takes to follow (<see cref="RiggedMob"/>'s easing).</summary>
    protected virtual float NoseTurnRate => 5.5f;

    /// <summary>A frame of a ridden animal: its clocks, clips and lean, never its AI.</summary>
    public virtual void TickRidden(float deltaTime)
    {
        TickCarried(deltaTime);
        ChooseGait();
    }

    /// <summary>Called on each carried frame with its footing, for a species whose clips follow it (a flyer settling
    /// on the ground and lifting off). Nothing by default.</summary>
    protected virtual void OnCarried(bool grounded)
    {
    }

    /// <inheritdoc />
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        // The saddle is part of the model, a part per seat, and so are the chests: shrunk to a point unless worn, in every
        // pass that poses the rig
        if (Type.Mount is not { } mount) return;
        if (mount.Chests != null && Bond is not { CarriesChests: true }) HidePart(skeleton, ChestsPart, parts);
        if (Bond is { Saddled: true }) return;
        for (var seat = 0; seat < mount.SeatCount; seat++) HidePart(skeleton, SaddlePartOf(seat), parts);
    }

    private static void HidePart(RigSkeleton skeleton, string part, Span<Matrix4x4> parts)
    {
        if (skeleton.IndexOf(part) is >= 0 and var index)
            parts[index] = Matrix4x4.CreateScale(HiddenPartScale) * parts[index];
    }

    /// <summary>The scale that hides a part by shrinking it about its pivot: far under a pixel, never degenerate.</summary>
    protected const float HiddenPartScale = 1e-4f;

    private bool IsDisturbedBy(IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsImmune || target.IsDead) continue;
            var range = WildlifeConfig.SleepWakeRangeBlocks * (target.IsSneaking ? WildlifeConfig.SleepSneakWakeFactor : 1f);
            if (Vector3.DistanceSquared(target.Eye, Position) <= range * range) return true;
        }
        return false;
    }

    // Lying down (asleep, or staying) takes the resting clip as the whole locomotion pair, eased in slowly; getting up
    // hands the pair back to the species
    private void ApplyRest()
    {
        if (RestingClip is not { } clip)
        {
            ApplyAwakeGait(WildlifeConfig.SleepRiseSeconds);
            return;
        }

        _running = false;
        Animation.CutAction();
        Animation.SetGait(clip, clip, WalkSpeed,
            _trust is { IsPleading: true } ? TamingConfig.PleadSettleSeconds : WildlifeConfig.SleepSettleSeconds);
    }

    /// <summary>Puts the locomotion pair an awake animal moves with back, faded in over
    /// <paramref name="blendSeconds"/>: idle and walk by default (a walker then finds its run by itself).</summary>
    protected virtual void ApplyAwakeGait(float blendSeconds)
    {
        _standing = StandingClip;
        Animation.SetGait(_standing, WalkGait.Clip, WalkGait.Speed, blendSeconds);
    }

    /// <summary>The clip it goes at when it does not run, and the speed that clip is authored at: its walk by default; a
    /// hunter creeping up has another.</summary>
    protected virtual (string Clip, float Speed) WalkGait => (EntityAnimator.WalkClip, WalkSpeed);

    /// <summary>Whether something other than a player it heeds keeps it on its feet (a sheep running from a raptor), so
    /// being drowsy does not stop it. False by default.</summary>
    protected virtual bool IsStartled => false;

    /// <summary>Gets it up at once, if it sleeps.</summary>
    protected void WakeUp()
    {
        if (_sleep != null && _sleep.Rouse()) ApplyRest();
    }

    /// <summary>The one number of its own a save keeps for its species (the seconds until a shorn sheep's fleece is
    /// back), or null for none.</summary>
    internal virtual int? SavedHabit => null;

    /// <summary>Puts back the <see cref="SavedHabit"/> a save recorded. Nothing by default.</summary>
    internal virtual void RestoreHabit(int saved)
    {
    }

    /// <summary>Which species this is.</summary>
    public abstract WildlifeKind Kind { get; }

    /// <summary>How fast a player walking into it shoves it aside.</summary>
    public abstract float ShoveSpeed { get; }

    // A herd at full health would otherwise fill the view with bars: an animal shows its own once it is hurt
    /// <inheritdoc />
    public override bool ShowsHealthbar => Health < MaxHealth;

    /// <summary>
    /// Whether the animal reacts to <paramref name="targets"/> this frame: true hands it the one the shared
    /// notice rule picks (<see cref="Mob.PickTarget"/>) to flee from, watch or charge; false leaves it
    /// wandering as if nobody were there.
    /// </summary>
    public abstract bool Heeds(IReadOnlyList<IMobTarget> targets);

    /// <summary>Whether the animal leaves <paramref name="target"/>, the one the notice rule picked for it, alone
    /// after all (a fire wisp and a friend of the wisps): it then wanders as if nobody were there. False by default.</summary>
    public virtual bool Ignores(IMobTarget target) => false;

    /// <summary>True once per attack, at the moment it lands (its clip's impact event); the manager then
    /// hurts every target <see cref="StrikeReaches"/> holds. Never for a species that does not attack.</summary>
    public virtual bool TryTakeStrike() => false;

    /// <summary>Whether the attack that just landed reaches a player whose eye is at <paramref name="eye"/>.</summary>
    public virtual bool StrikeReaches(Vector3 eye) => false;

    /// <summary>The damage one landed attack deals.</summary>
    public virtual int StrikeDamage => 0;

    /// <summary>The status effect (by name) a landed attack gives its target, or null for none.</summary>
    public virtual string? StrikeEffect => null;

    /// <summary>How long that effect lasts, as a share of its own time.</summary>
    public virtual float StrikeEffectScale => 1f;

    /// <summary>The horizontal shove a landed attack gives its target.</summary>
    public virtual float StrikeKnockbackSpeed => 0f;

    /// <summary>The upward pop a landed attack gives its target.</summary>
    public virtual float StrikeKnockbackLift => 0f;

    /// <summary>Whether the animal's whole body is a blow right now (a launched scorchback): the manager then hurts
    /// every player and mob it touches, each once (<see cref="TryClaimRamHit"/>), with <see cref="StrikeDamage"/>.</summary>
    public virtual bool IsRamming => false;

    /// <summary>What kind of hit its ram is, which decides the guards that turn it.</summary>
    public virtual HitKind RamKind => HitKind.Melee;

    /// <summary>The middle and the half edge of what of it rams: its whole body by default; a horned head goes before a long
    /// one.</summary>
    public virtual (Vector3 Center, float HalfExtent) RamFront => (Position, BodyHalfExtent);

    private string? _voice;

    /// <summary>Has it heard: <paramref name="group"/> sounds where it stands, for everybody near it (the manager takes it
    /// once a frame, <see cref="TakeVoice"/>). Nothing on a client, whose mirrors hear the server's.</summary>
    protected void Voice(string group) => _voice = group;

    /// <summary>The sound it made since the last take, or null.</summary>
    public string? TakeVoice()
    {
        var voice = _voice;
        _voice = null;
        return voice;
    }

    /// <summary>Whether its front rider can have it ram (<see cref="TryRam"/>). False by default.</summary>
    public virtual bool CanRam => false;

    /// <summary>Its rider asks it to ram: whether it does, being rested and up to it. Authoritative side; the rider's own side
    /// adds the rush (<see cref="Player.Riding.RideSession.Ram"/>).</summary>
    public virtual bool TryRam() => false;

    /// <summary>True the first time <paramref name="victim"/> is touched during the current ram, so one lunge
    /// hits a body once however long they overlap. Never for a species that does not ram.</summary>
    public virtual bool TryClaimRamHit(object victim) => false;

    /// <summary>Whether its first claimed ram also breaks it (a tumbleweed): the manager then plays its death sound
    /// there, since no strike does. False by default (a scorchback rams and lives).</summary>
    public virtual bool BreaksOnRam => false;

    /// <summary>The status effect its skin puts on whoever touches it unprotected (a dart frog's venom: on a player
    /// who walks into it barefoot, <c>WildlifeManager</c>, or strikes it bare-handed, <c>MobStrikes</c>), or null.</summary>
    public virtual string? TouchEffect => null;

    /// <summary>Whether it has left where it belongs for good (an earthworm off its patch of earth): the manager then
    /// fades it out like a critter whose hours ended. False by default.</summary>
    public virtual bool HasStrayed => false;

    /// <summary>A noise that carries <paramref name="radius"/> blocks went off at <paramref name="at"/> (a block broken, a blow
    /// struck, a blast). Nothing by default; what it may wake (a T-rex) listens. Authoritative side.</summary>
    public virtual void Hear(Vector3 at, float radius)
    {
    }

    /// <summary>The wind this frame, told to every animal before it moves: the unit downwind
    /// <paramref name="direction"/> (x, z) and whether a storm blows. Nothing by default; what the wind carries (a
    /// tumbleweed) keeps it.</summary>
    public virtual void FeelWind(Vector2 direction, bool stormy)
    {
    }

    /// <summary>The hour this frame, told to every animal before it moves: <paramref name="night"/> is
    /// <c>DayCycle.NightFactor</c> (0 full day .. 1 full night). Nothing by default; a creature of the night that
    /// must be gone by morning (a giant scarab on the surface) keeps it.</summary>
    public virtual void FeelHour(float night, float deltaTime, ChunkManager chunks)
    {
    }

    /// <summary>What a client's mirror cannot read from the velocity alone (a flyer sitting on the ground),
    /// packed into the byte a server broadcasts beside the animal; 0 for a species with nothing to tell.</summary>
    public virtual byte Posture => 0;

    /// <summary>A client's mirror takes the server's <see cref="Posture"/>.</summary>
    public virtual void MirrorPosture(byte posture)
    {
    }

    /// <summary>The <see cref="Posture"/> a mirror must be told for <paramref name="clip"/> to be the loop it shows
    /// (a perched flyer's idle, a vulture's dive): what a preview that has no server sets (DevStudio). 0 by default.</summary>
    public virtual byte PostureShowing(string clip) => 0;

    /// <summary>The byte a server broadcasts beside the animal: its <see cref="Posture"/>, for a species that sleeps its top
    /// bit says whether it is asleep, and for one that can be tamed the bit under it whether it pleads for food.</summary>
    public byte NetPosture
    {
        get
        {
            var posture = Posture;
            if (_sleep != null) posture = (byte)((posture & ~AsleepBit) | (IsAsleep ? AsleepBit : 0));
            if (_trust != null) posture = (byte)((posture & ~PleadingBit) | (_trust.IsPleading ? PleadingBit : 0));
            return posture;
        }
    }

    /// <summary>A client's mirror takes the server's <see cref="NetPosture"/>.</summary>
    public void MirrorNetPosture(byte posture)
    {
        if (_trust != null)
        {
            var resting = RestingClip;
            _trust.MirrorPleading((posture & PleadingBit) != 0);
            if (RestingClip != resting) ApplyRest();
            posture = (byte)(posture & ~PleadingBit);
        }

        if (_sleep == null)
        {
            MirrorPosture(posture);
            return;
        }

        // Waking comes before the posture it frees, lying down after the one it settled in
        var asleep = (posture & AsleepBit) != 0;
        if (!asleep && _sleep.Mirror(false)) ApplyRest();
        MirrorPosture((byte)(posture & ~AsleepBit));
        if (asleep && _sleep.Mirror(true)) ApplyRest();
    }

    /// <summary>The clip a walker moves with above its walk (a deer's or a boar's <c>run</c>), or null for
    /// one that only walks.</summary>
    protected virtual string? RunClip => null;

    /// <summary>The speed <see cref="RunClip"/> is authored at, and the top of the range the gait is judged in.</summary>
    protected virtual float RunSpeed => WalkSpeed;

    /// <summary>Whether the action clip now playing is an idle habit (grazing, rooting, a look around) that
    /// starting to run breaks off, rather than an attack that must play out.</summary>
    protected virtual bool IdleActionPlaying => false;

    /// <summary>Called each frame the animal heeds nobody: its species' idle habits. Nothing by default.</summary>
    protected virtual void IdleTick(float deltaTime)
    {
    }

    /// <summary>The squared horizontal distance to the nearest target a hit could hurt, or
    /// <see cref="float.PositiveInfinity"/>: what an animal's wariness is judged by (a creative or flying
    /// player does not spook it).</summary>
    protected float NearestThreatSquared(IReadOnlyList<IMobTarget> targets)
    {
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].IsImmune) continue;
            var eye = targets[i].Eye;
            var dx = eye.X - Position.X;
            var dz = eye.Z - Position.Z;
            nearest = MathF.Min(nearest, dx * dx + dz * dz);
        }
        return nearest;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        // Asleep, or settled where it was told to stay, it lies where it is; drowsy (or wanting a nap) with nobody to mind it stops its stroll and its
        // habits, so it comes to rest and can lie down
        if (IsAsleep || WantsToSettle || ((IsDrowsy || IsNapping) && target == null && !IsStartled && !IsDying))
        {
            base.Locomote(Vector3.Zero, null, null, deltaTime, chunks);
            return;
        }

        if (target == null && !IsDying) IdleTick(deltaTime);
        ChooseGait();
        // Running away, the ledge caution must not make an exception for the player it flees from
        base.Locomote(move, FacesTarget ? target : null, wander, deltaTime, chunks);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        ChooseGait();
        base.AnimateMirror(deltaTime);
    }

    /// <summary>The looping clip a mount of a kind that has one stands in under a rider (an ostrich carries its long neck low,
    /// out of its rider's view); any other just stands in its idle clip.</summary>
    public const string RiddenClip = "ridden";

    private string StandingClip => IsRidden && Animation.HasClip(RiddenClip) ? RiddenClip : EntityAnimator.IdleClip;

    /// <summary>
    /// Picks the locomotion clip by the horizontal speed: the run above
    /// <see cref="WildlifeConfig.RunGaitFraction"/> of the way from the walk speed to the run speed, the walk
    /// again below <see cref="WildlifeConfig.RunGaitFallFraction"/>. Breaking into the run cuts an idle habit
    /// short. Reads only the velocity, so a client's mirror walks and runs exactly as the server's animal does.
    /// </summary>
    private void ChooseGait()
    {
        if (RestingClip != null || RunClip is not { } run) return;
        var standing = StandingClip;

        var velocity = Velocity;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        var fraction = _running ? WildlifeConfig.RunGaitFallFraction : WildlifeConfig.RunGaitFraction;
        var running = speed > MathUtils.Lerp(WalkSpeed, RunSpeed, fraction);
        if (running == _running && standing == _standing) return;

        _running = running;
        _standing = standing;
        Animation.SetGait(standing, running ? run : WalkGait.Clip, running ? RunSpeed : WalkGait.Speed);
        if (running && IdleActionPlaying) Animation.CutAction();
    }

    /// <summary>Finds its locomotion pair anew over <paramref name="blendSeconds"/>, for a species that just changed what it
    /// walks and runs with.</summary>
    protected void Regait(float blendSeconds)
    {
        _running = false;
        ApplyAwakeGait(blendSeconds);
        ChooseGait();
    }

    /// <summary>Whether the animal moves in its run gait right now.</summary>
    public bool IsRunning => _running;

    /// <summary>The death of a body whose own clip lays it down: it lies where it fell and shrinks away at the very end, in
    /// place of the shared fall backward (<see cref="RiggedMob.ShapeEffect"/>).</summary>
    protected Matrix4x4 ShrinkAway(Vector3 feet) =>
        ScaledAt(feet, MathF.Max(0.001f, 1f - MathUtils.EaseInCubic(MathUtils.InverseLerp(0.8f, 1f, DeathProgress))));

    /// <summary>The body scaled about its <paramref name="feet"/>.</summary>
    protected static Matrix4x4 ScaledAt(Vector3 feet, float scale) =>
        Matrix4x4.CreateTranslation(-feet) * Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(feet);

    /// <summary>A uniform roll in <paramref name="min"/>..<paramref name="max"/>, for the idle habits' timers.</summary>
    protected static float Roll(float min, float max) => MathUtils.Lerp(min, max, Random.Shared.NextSingle());
}
