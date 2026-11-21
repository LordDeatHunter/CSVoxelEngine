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
/// and what a mirror cannot tell from the velocity rides its <see cref="Posture"/>. Main thread only.
/// </summary>
public abstract class Animal : RealmMob
{
    private bool _running;

    /// <param name="moveSpeed">The speed its walk (or fly) clip is authored at.</param>
    /// <param name="flight">Makes the species a flyer; null walks.</param>
    protected Animal(EntityType type, Vector3 position, float moveSpeed, bool spawnIn, FlightTuning? flight = null)
        : base(type, position, moveSpeed, spawnIn, flight)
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

    /// <summary>What a client's mirror cannot read from the velocity alone (a flyer sitting on the ground),
    /// packed into the byte a server broadcasts beside the animal; 0 for a species with nothing to tell.</summary>
    public virtual byte Posture => 0;

    /// <summary>A client's mirror takes the server's <see cref="Posture"/>.</summary>
    public virtual void MirrorPosture(byte posture)
    {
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
        if (RunClip is not { } run) return;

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
