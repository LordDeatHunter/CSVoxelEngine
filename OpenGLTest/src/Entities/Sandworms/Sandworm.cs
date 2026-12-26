using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The desert boss: one <see cref="Mob"/> whose position is its head and whose body is a
/// <see cref="SandwormChain"/> of rigid segments sharing the one health pool, steered by a
/// <see cref="SandwormBrain"/>. It burrows virtually (no block is ever edited): a segment under the sand surface
/// is simply not exposed, so it can neither be hit nor hit anyone, except that a breaching head bites from under
/// its target. The body hit tests (<see cref="OverlapsBox"/>, <see cref="AimPointFrom"/>) and the damage
/// split (head full, body <see cref="SandwormConfig.BodyDamageShare"/>) read the segment boxes. Main thread only.
/// </summary>
public sealed class Sandworm : Mob
{
    /// <summary>The entity file name.</summary>
    public const string EntityName = "sandworm";

    private readonly bool[] _exposed = new bool[SandwormConfig.SegmentCount];
    private readonly float[] _ground = new float[SandwormConfig.SegmentCount];
    private readonly bool[] _visible = new bool[SandwormConfig.SegmentCount];
    private float _contactCooldown;

    // A client's copy never runs the brain: it replays what the server sends; null in the authoritative world
    private SandwormMirror? _mirror;

    /// <param name="type">The sandworm entity type.</param>
    /// <param name="head">The head's starting center (under the sand for a fresh worm).</param>
    /// <param name="heading">Initial yaw in radians.</param>
    /// <param name="roll">The 0..1 source of the dive-or-slide pick (a test seam; random by default).</param>
    public Sandworm(EntityType type, Vector3 head, float heading = 0f, Func<float>? roll = null) : base(type, head)
    {
        Facing = heading;
        Brain = new SandwormBrain(heading, roll ?? Random.Shared.NextSingle);
        Chain = new SandwormChain(head, new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)));
    }

    /// <summary>The chain of segments (segment 0 is the head, at <see cref="Mob.Position"/>).</summary>
    public SandwormChain Chain { get; }

    /// <summary>The brain driving the head.</summary>
    public SandwormBrain Brain { get; }

    /// <summary>Where the last blow a plated body segment deflected landed, until the looks take it (cosmetic).</summary>
    public Vector3? LastDeflect { get; set; }

    /// <summary>The current phase (the server's, on a client mirror).</summary>
    public SandwormPhase Phase => _mirror?.Phase ?? Brain.Phase;

    /// <summary>Seconds spent in the current phase.</summary>
    public float PhaseSeconds => _mirror?.PhaseSeconds ?? Brain.PhaseSeconds;

    /// <summary>How close the worm is to surfacing, 0..1: what the sand telegraph reads.</summary>
    public float Telegraph => _mirror?.Telegraph ?? Brain.Telegraph;

    /// <summary>Where the worm is heading to surface while digging, or the point its set piece is laid out
    /// from.</summary>
    public Vector3 SurfacePoint => _mirror?.SurfacePoint ?? Brain.SurfacePoint;

    /// <summary>The yaw its set piece is laid out by (<see cref="SandwormBrain.SurfaceYaw"/>).</summary>
    public float SurfaceYaw => _mirror?.SurfaceYaw ?? Brain.SurfaceYaw;

    /// <summary>The sand points marked this step for an eruption to come (the brain's, or a mirror's own ridge's, ring's
    /// and tail slam's), for the looks.</summary>
    public IReadOnlyList<Vector3> SandMarks => _mirror?.Marks ?? Brain.SandMarks;

    /// <summary>The sand points that erupted this step (the brain's, or a mirror's own), for the looks.</summary>
    public IReadOnlyList<Vector3> SandBursts => _mirror?.Bursts ?? Brain.SandBursts;

    /// <summary>Whether the server sends this worm's surfacing point (<see cref="SurfacePoint"/>) to its clients: while
    /// it digs toward one, and through every set piece laid out from one (a ridge's start, where a tail slam comes down, the
    /// center of a circle and a ring).</summary>
    public bool SendsSurfacePoint =>
        Phase is SandwormPhase.Ridge or SandwormPhase.TailSlam or SandwormPhase.Circle or SandwormPhase.Ring
        || (Phase == SandwormPhase.Dig && Telegraph > 0f);

    /// <summary>Whether this worm is a client's display-only copy of the server's.</summary>
    public bool IsMirror => _mirror != null;

    /// <summary>Makes this worm a client mirror: its phase and target come from the server, never its brain.</summary>
    internal void MarkMirror() => _mirror = new SandwormMirror();

    /// <summary>A mirror takes the server's phase (a change restarts the phase clock).</summary>
    internal void MirrorPhase(SandwormPhase phase) => _mirror?.TakePhase(phase);

    /// <summary>A mirror takes the point the server says the worm will surface at (or lays its set piece out from), that
    /// set piece's yaw, and how near the blow is (0..1).</summary>
    internal void MirrorTarget(Vector3 point, float yaw, float telegraph) => _mirror?.TakeTarget(point, yaw, telegraph);

    /// <summary>A mirror forgets how near the blow is (the server sends a point only while there is one).</summary>
    internal void ClearMirrorTarget() => _mirror?.ClearTarget();

    /// <inheritdoc />
    public override float BodyHalfExtent => SandwormConfig.HeadRadiusBlocks;

    /// <inheritdoc />
    public override float BodyHalfHeight => SandwormConfig.HeadRadiusBlocks;

    /// <inheritdoc />
    public override float HeadAboveCenter => SandwormConfig.HeadRadiusBlocks + 1f;

    /// <inheritdoc />
    public override float DeathSeconds => SandwormConfig.DeathSeconds;

    /// <inheritdoc />
    public override Vector3 Velocity => _mirror?.Velocity ?? Brain.Velocity;

    /// <inheritdoc />
    protected override void SetVelocity(Vector3 velocity)
    {
        // The brain owns the head's motion; a restore only puts back health and facing, and a mirror
        // keeps the velocity the server sent
        if (_mirror != null) _mirror.Velocity = velocity;
    }

    /// <summary>A boss is never knocked about by a blow.</summary>
    public override void Shove(Vector3 direction, float speed)
    {
    }

    /// <summary>The half extent of segment <paramref name="index"/>'s hit box.</summary>
    public static float SegmentHalfExtent(int index) => SandwormConfig.HeadRadiusBlocks * SandwormChain.ScaleOf(index);

    /// <summary>Whether segment <paramref name="index"/> stood above the sand last update, and so can be hit and drawn.</summary>
    public bool IsExposed(int index) => _exposed[index];

    /// <summary>Whether any part of segment <paramref name="index"/> stood above the sand last update, so it is drawn
    /// (looser than <see cref="IsExposed"/>, which needs a quarter of it clear to be hit).</summary>
    public bool IsVisible(int index) => _visible[index];

    /// <summary>Radial scale of the inner tooth ring, fully dilated while breaching, flying or sliding.</summary>
    public float MouthScale { get; private set; } = SandwormConfig.MouthRestScale;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsVisible(0);

    /// <inheritdoc />
    public override bool IsBoss => true;

    /// <summary>It swims through the sand.</summary>
    protected override bool Suffocates => false;

    /// <inheritdoc />
    /// <remarks>The head dead-reckons along the mirrored velocity itself and drags the chain (<see cref="AnimateMirrorFrame"/>).</remarks>
    protected override bool SmoothsMirror => false;

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        var open = IsDying || Phase is SandwormPhase.Breach or SandwormPhase.Air or SandwormPhase.Dash;
        MouthScale = MathUtils.Damp(MouthScale, open ? 1f : SandwormConfig.MouthRestScale,
            SandwormConfig.MouthEaseRate, deltaTime);
    }

    /// <summary>True when the contact cooldown has run out, so the next touch may land.</summary>
    public bool CanHit => _contactCooldown <= 0f;

    /// <summary>Starts the cooldown after a hit landed.</summary>
    public void NoteHit() => _contactCooldown = SandwormConfig.ContactCooldownSeconds;

    /// <summary>
    /// Advances the worm: ticks its life clocks, lets the brain steer the head toward
    /// <paramref name="target"/> (null for none) over the sand <paramref name="groundAt"/> describes (surface
    /// height and whether it is sand under a world x and z), moves the head, drags the chain after it and
    /// refreshes which segments are exposed. A dying worm only plays its death.
    /// </summary>
    public void Update(float deltaTime, Vector3? target, Func<float, float, (float SurfaceY, bool OnSand)> groundAt,
        Vector3 targetVelocity = default)
    {
        AnimateMirror(deltaTime);
        _contactCooldown = MathF.Max(0f, _contactCooldown - deltaTime);
        if (!IsDying)
        {
            var (surface, onSand) = groundAt(Position.X, Position.Z);
            Brain.Update(deltaTime, new SandwormSenses(Position, target, surface, onSand, targetVelocity, Chain[Chain.Count - 1]));
            Position += Brain.Velocity * deltaTime;
            Facing = Brain.Heading;
            PoseBody(groundAt, deltaTime);
        }

        RefreshExposure();
    }

    /// <summary>
    /// Advances a client mirror one frame: its life clocks and mouth, the head dead-reckoned along the server's
    /// velocity (a snapshot snaps it back), the chain dragged after it and the exposed segments refreshed
    /// over the sand <paramref name="groundAt"/> describes. A dying mirror only plays its death.
    /// </summary>
    public void AnimateMirrorFrame(float deltaTime, Func<float, float, (float SurfaceY, bool OnSand)> groundAt)
    {
        AnimateMirror(deltaTime);
        if (!IsDying && _mirror != null)
        {
            Position += _mirror.Velocity * deltaTime;
            _mirror.Step(deltaTime);
            PoseBody(groundAt, deltaTime);
        }

        RefreshExposure();
    }

    // The chain dragged after the head, then whatever the phase makes of the body
    private void PoseBody(Func<float, float, (float SurfaceY, bool OnSand)> groundAt, float deltaTime)
    {
        Chain.Follow(Position);
        for (var i = 0; i < Chain.Count; i++) _ground[i] = groundAt(Chain[i].X, Chain[i].Z).SurfaceY;
        SandwormPosture.Shape(Chain, Phase, _ground, deltaTime);
    }

    /// <summary>
    /// Whether the worm's current contact touches the body of a player whose eye is at <paramref name="eye"/>:
    /// the head (even still under the sand, since it bites from below) while it chomps, any exposed segment while
    /// it slides. <paramref name="from"/> is the touching segment's center.
    /// </summary>
    public bool Touches(Vector3 eye, out Vector3 from)
    {
        from = Position;
        switch (Brain.Contact)
        {
            case SandwormContact.Chomp:
                return MobTargets.BodyTouches(eye, Position, SegmentHalfExtent(0));
            case SandwormContact.Slide:
                for (var i = 0; i < Chain.Count; i++)
                {
                    if (!_exposed[i] || !MobTargets.BodyTouches(eye, Chain[i], SegmentHalfExtent(i))) continue;
                    from = Chain[i];
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public override bool OverlapsBox(Vector3 center, float halfExtent)
    {
        for (var i = 0; i < Chain.Count; i++)
        {
            if (!_exposed[i]) continue;
            var d = center - Chain[i];
            var reach = halfExtent + SegmentHalfExtent(i) + 0.05f;
            if (MathF.Abs(d.X) <= reach && MathF.Abs(d.Y) <= reach && MathF.Abs(d.Z) <= reach) return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override bool RayMeetsBody(Vector3 origin, Vector3 direction, float range, float margin, out float t)
    {
        t = range;
        var met = false;
        for (var i = 0; i < Chain.Count; i++)
        {
            if (!_exposed[i]) continue;
            var half = new Vector3(SegmentHalfExtent(i) + margin);
            if (!RayMeetsBox(Chain[i], half, origin, direction, t, out var at)) continue;
            t = at;
            met = true;
        }
        return met;
    }

    /// <inheritdoc />
    public override Vector3? AimPointFrom(Vector3 from)
    {
        var index = NearestExposed(from);
        if (index < 0) return null;
        // A segment half under the sand is aimed at over its top, so the line of sight clears the sand
        var center = Chain[index];
        var lift = MathF.Max(center.Y + SegmentHalfExtent(index) * 0.4f, _ground[index] + 0.3f);
        return new Vector3(center.X, lift, center.Z);
    }

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        // The head and the tail take the blow whole; every plated body segment between them deflects most of it
        var index = NearestExposed(from);
        if (index <= 0 || index == Chain.Count - 1) return amount;
        LastDeflect = Chain[index];
        return Math.Max(1, (int)MathF.Round(amount * SandwormConfig.BodyDamageShare));
    }

    private int NearestExposed(Vector3 from)
    {
        var best = -1;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < Chain.Count; i++)
        {
            if (!_exposed[i]) continue;
            var distance = Vector3.DistanceSquared(from, Chain[i]);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = i;
        }
        return best;
    }

    private void RefreshExposure()
    {
        for (var i = 0; i < Chain.Count; i++)
        {
            var center = Chain[i];
            var surface = _ground[i];
            // At least a quarter of the segment above the sand
            _exposed[i] = center.Y >= surface - SegmentHalfExtent(i) * 0.5f;
            _visible[i] = center.Y + SegmentHalfExtent(i) > surface;
        }
    }
}
