using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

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

    private readonly AnimalSleep? _sleep;
    private bool _running;

    /// <param name="moveSpeed">The speed its walk (or fly) clip is authored at.</param>
    /// <param name="flight">Makes the species a flyer; null walks.</param>
    protected Animal(EntityType type, Vector3 position, float moveSpeed, bool spawnIn, FlightTuning? flight = null)
        : base(type, position, moveSpeed, spawnIn, flight)
    {
        if (Animation.HasClip(SleepClip))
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
        IsGrounded && !Animation.IsActionPlaying
        && new Vector2(Velocity.X, Velocity.Z).LengthSquared()
        <= EntityAnimator.MovingSpeedThreshold * EntityAnimator.MovingSpeedThreshold;

    /// <summary>
    /// One frame of its sleep at <paramref name="night"/> (<c>DayCycle.NightFactor</c>, 0..1), before the
    /// manager asks whom it heeds: drowsy, at ease (<see cref="RestsEasy"/>) and with nobody close it lies down;
    /// it gets up with the morning, when its ease ends, or when a target a hit could hurt comes within
    /// <see cref="WildlifeConfig.SleepWakeRangeBlocks"/> (a sneaking one only at
    /// <see cref="WildlifeConfig.SleepSneakWakeFactor"/> of it). Nothing for a species that does not sleep.
    /// </summary>
    public void TickSleep(float night, IReadOnlyList<IMobTarget> targets, float deltaTime)
    {
        if (_sleep == null) return;
        if (_sleep.Tick(night, RestsEasy && !IsDying, IsDisturbedBy(targets), deltaTime)) ApplySleep();
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0 && _sleep != null && _sleep.Rouse()) ApplySleep();
    }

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

    // Lying down takes the sleep clip as the whole locomotion pair, eased in slowly; getting up hands the
    // pair back to the species
    private void ApplySleep()
    {
        if (!IsAsleep)
        {
            ApplyAwakeGait(WildlifeConfig.SleepRiseSeconds);
            return;
        }

        _running = false;
        Animation.CutAction();
        Animation.SetGait(SleepClip, SleepClip, WalkSpeed, WildlifeConfig.SleepSettleSeconds);
    }

    /// <summary>Puts the locomotion pair an awake animal moves with back, faded in over
    /// <paramref name="blendSeconds"/>: idle and walk by default (a walker then finds its run by itself).</summary>
    protected virtual void ApplyAwakeGait(float blendSeconds) =>
        Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, WalkSpeed, blendSeconds);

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

    /// <summary>The horizontal shove a landed attack gives its target.</summary>
    public virtual float StrikeKnockbackSpeed => 0f;

    /// <summary>The upward pop a landed attack gives its target.</summary>
    public virtual float StrikeKnockbackLift => 0f;

    /// <summary>Whether the animal's whole body is a blow right now (a launched scorchback): the manager then hurts
    /// every player and mob it touches, each once (<see cref="TryClaimRamHit"/>), with <see cref="StrikeDamage"/>.</summary>
    public virtual bool IsRamming => false;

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

    /// <summary>The wind this frame, told to every animal before it moves: the unit downwind
    /// <paramref name="direction"/> (x, z) and whether a storm blows. Nothing by default; what the wind carries (a
    /// tumbleweed) keeps it.</summary>
    public virtual void FeelWind(Vector2 direction, bool stormy)
    {
    }

    /// <summary>What a client's mirror cannot read from the velocity alone (a flyer sitting on the ground),
    /// packed into the byte a server broadcasts beside the animal; 0 for a species with nothing to tell.</summary>
    public virtual byte Posture => 0;

    /// <summary>A client's mirror takes the server's <see cref="Posture"/>.</summary>
    public virtual void MirrorPosture(byte posture)
    {
    }

    /// <summary>The byte a server broadcasts beside the animal: its <see cref="Posture"/>, and for a species that
    /// sleeps its top bit says whether it is asleep.</summary>
    public byte NetPosture =>
        _sleep == null ? Posture : (byte)((Posture & ~AsleepBit) | (IsAsleep ? AsleepBit : 0));

    /// <summary>A client's mirror takes the server's <see cref="NetPosture"/>.</summary>
    public void MirrorNetPosture(byte posture)
    {
        if (_sleep == null)
        {
            MirrorPosture(posture);
            return;
        }

        // Waking comes before the posture it frees, lying down after the one it settled in
        var asleep = (posture & AsleepBit) != 0;
        if (!asleep && _sleep.Mirror(false)) ApplySleep();
        MirrorPosture((byte)(posture & ~AsleepBit));
        if (asleep && _sleep.Mirror(true)) ApplySleep();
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
        // Asleep it lies where it is; drowsy (or wanting a nap) with nobody to mind it stops its stroll and its
        // habits, so it comes to rest and can lie down
        if (IsAsleep || ((IsDrowsy || IsNapping) && target == null && !IsDying))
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

    /// <summary>
    /// Picks the locomotion clip by the horizontal speed: the run above
    /// <see cref="WildlifeConfig.RunGaitFraction"/> of the way from the walk speed to the run speed, the walk
    /// again below <see cref="WildlifeConfig.RunGaitFallFraction"/>. Breaking into the run cuts an idle habit
    /// short. Reads only the velocity, so a client's mirror walks and runs exactly as the server's animal does.
    /// </summary>
    private void ChooseGait()
    {
        if (IsAsleep || RunClip is not { } run) return;

        var velocity = Velocity;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        var fraction = _running ? WildlifeConfig.RunGaitFallFraction : WildlifeConfig.RunGaitFraction;
        var running = speed > MathUtils.Lerp(WalkSpeed, RunSpeed, fraction);
        if (running == _running) return;

        _running = running;
        Animation.SetGait(EntityAnimator.IdleClip, running ? run : EntityAnimator.WalkClip, running ? RunSpeed : WalkSpeed);
        if (running && IdleActionPlaying) Animation.CutAction();
    }

    /// <summary>Whether the animal moves in its run gait right now.</summary>
    public bool IsRunning => _running;

    /// <summary>A uniform roll in <paramref name="min"/>..<paramref name="max"/>, for the idle habits' timers.</summary>
    protected static float Roll(float min, float max) => MathUtils.Lerp(min, max, Random.Shared.NextSingle());
}
