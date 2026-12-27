using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The desert boss: one <see cref="Mob"/> whose position is its head and whose body is a
/// <see cref="SandwormChain"/> of rigid segments sharing the one health pool, steered by a
/// <see cref="SandwormBrain"/>. It burrows virtually (no block is ever edited): a segment under the sand surface
/// is simply not exposed, so it can neither be hit nor hit anyone, except that a breaching head bites from under
/// its target. The body hit tests (<see cref="OverlapsBox"/>, <see cref="RayMeetsBody"/>, <see cref="AimPoints"/>) read
/// every segment that is drawn, as it is drawn (<see cref="SandwormBody"/>), and the damage split (head and tail full,
/// body <see cref="PlateShare"/>) the one struck. Main thread only.
/// </summary>
public sealed class Sandworm : Mob
{
    /// <summary>The entity file name.</summary>
    public const string EntityName = "sandworm";

    private readonly bool[] _exposed = new bool[SandwormConfig.SegmentCount];
    private readonly float[] _ground = new float[SandwormConfig.SegmentCount];
    private readonly bool[] _visible = new bool[SandwormConfig.SegmentCount];
    private float _contactCooldown;
    // Its health last step: what it lost since is told to the brain
    private int _healthBefore;
    private int _struck;
    private byte _blows;
    // Where a server's body was a moment ago; null everywhere else (KeepTrail)
    private SandwormTrail? _trail;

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

    /// <summary>Whether its health is under <see cref="SandwormConfig.EnrageShare"/>: its second phase.</summary>
    public bool IsEnraged => Health <= MaxHealth * SandwormConfig.EnrageShare;

    /// <summary>Whether its plates stand open (it stands in the sand, <see cref="SandwormColumn"/>): a blow meets flesh
    /// wherever it lands, and hurts more than whole.</summary>
    public bool IsOpen => !IsDying && SandwormColumn.IsOpen(Phase, PhaseSeconds);

    /// <summary>The share of a blow a plated body segment lets through.</summary>
    public float PlateShare => IsEnraged ? SandwormConfig.BodyDamageShareEnraged : SandwormConfig.BodyDamageShare;

    /// <summary>The segment the last blow landed on (0 before any).</summary>
    public int StruckSegment => _struck;

    /// <summary>Seconds since the last blow landed; long ago before any.</summary>
    public float SinceStruck { get; private set; } = 100f;

    /// <summary>Makes the worm remember where its body just was, for a server whose players see it late.</summary>
    internal void KeepTrail() => _trail = new SandwormTrail();

    /// <summary>What a client is sent of the last blow, so it flinches and sparks where the server's worm was struck: the
    /// segment in the low four bits, a count of the blows in the high byte.</summary>
    internal ushort PackBlow() => (ushort)(_blows << 8 | _struck);

    /// <summary>A mirror takes <see cref="PackBlow"/>; a count that moved is a new blow. <paramref name="fresh"/> is a worm
    /// just met, whose blows were struck before.</summary>
    internal void MirrorBlow(ushort packed, bool fresh = false)
    {
        var blows = (byte)(packed >> 8);
        if (blows == _blows) return;
        _blows = blows;
        if (!fresh) NoteBlow(Math.Min(packed & 0xF, Chain.Count - 1));
    }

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

    /// <summary>The far point a standing worm lobs at (<see cref="SandwormBrain.AimPoint"/>).</summary>
    public Vector3 AimPoint => _mirror?.AimPoint ?? Brain.AimPoint;

    /// <summary>The sand points marked this step for an eruption to come (the brain's, or a mirror's own ridge's, ring's
    /// and tail slam's), for the looks.</summary>
    public IReadOnlyList<Vector3> SandMarks => _mirror?.Marks ?? Brain.SandMarks;

    /// <summary>The sand points that erupted this step (the brain's, or a mirror's own), for the looks.</summary>
    public IReadOnlyList<Vector3> SandBursts => _mirror?.Bursts ?? Brain.SandBursts;

    /// <summary>Whether the server sends this worm's surfacing point (<see cref="SurfacePoint"/>) to its clients: while
    /// it digs toward one or dives at one, all the while it stands (its root), and through every set piece laid out
    /// from one (a ridge's start, where a tail slam, a leap or a glob comes down, the center of a circle, a ring, a coil and a call's mounds).</summary>
    public bool SendsSurfacePoint =>
        Phase is SandwormPhase.Ridge or SandwormPhase.TailSlam or SandwormPhase.Circle or SandwormPhase.Ring
            or SandwormPhase.Call or SandwormPhase.Leap or SandwormPhase.Quicksand or SandwormPhase.Coil
        || SandwormColumn.Holds(Phase)
        || (Phase is SandwormPhase.Dig or SandwormPhase.Air && Telegraph > 0f);

    /// <summary>Whether this worm is a client's display-only copy of the server's.</summary>
    public bool IsMirror => _mirror != null;

    /// <summary>Makes this worm a client mirror: its phase and target come from the server, never its brain.</summary>
    internal void MarkMirror() => _mirror = new SandwormMirror();

    /// <summary>A mirror takes the server's phase (a change restarts the phase clock).</summary>
    internal void MirrorPhase(SandwormPhase phase) => _mirror?.TakePhase(phase);

    /// <summary>A mirror takes the point the server says the worm will surface at (or lays its set piece out from), that
    /// set piece's yaw, how near the blow is (0..1) and the far point it aims at.</summary>
    internal void MirrorTarget(Vector3 point, float yaw, float telegraph, Vector3 aim = default) =>
        _mirror?.TakeTarget(point, yaw, telegraph, aim);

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

    /// <summary>The radius of segment <paramref name="index"/>, for what it touches.</summary>
    public static float SegmentHalfExtent(int index) => SandwormConfig.HeadRadiusBlocks * SandwormChain.ScaleOf(index);

    /// <summary>Whether a good part of segment <paramref name="index"/> stood above the sand last update, so its touch
    /// hurts.</summary>
    public bool IsExposed(int index) => _exposed[index];

    /// <summary>Whether any part of segment <paramref name="index"/> stood above the sand last update, so it is drawn, and
    /// can be hit.</summary>
    public bool IsVisible(int index) => _visible[index];

    /// <summary>The waves that run down its body and how far its mouth stands open.</summary>
    internal SandwormPulse Pulse { get; } = new();

    private static readonly Vector3 RageLinear = ColorSpace.SrgbToLinear(SandwormConfig.RageColor);

    private static readonly Vector3 FleshLinear = ColorSpace.SrgbToLinear(SandwormStandConfig.FleshColor);

    /// <summary>Raw and hot in its second phase, and flushed with a slow beat while its plates stand open.</summary>
    public override Vector4 BodyTint
    {
        get
        {
            var rage = IsEnraged && !IsDying ? SandwormConfig.RageTint : 0f;
            if (!IsOpen) return new Vector4(rage > 0f ? RageLinear : Vector3.Zero, rage);
            var flesh = SandwormStandConfig.FleshTint
                        + SandwormStandConfig.FleshBeat * MathF.Sin(PhaseSeconds * MathF.Tau / SandwormStandConfig.FleshBeatSeconds);
            return new Vector4(Vector3.Lerp(RageLinear, FleshLinear, flesh / (flesh + rage)), MathF.Max(flesh, rage));
        }
    }

    /// <inheritdoc />
    /// <remarks>A plate rings; the head and the tail are flesh, and so is all of it once the plates are open.</remarks>
    public override string? HitSoundGroup => IsPlated(_struck) ? SfxLibrary.WormPlateGroup : base.HitSoundGroup;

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
        SinceStruck += deltaTime;
        Pulse.Step(Stance, Velocity.Length(), DeathProgress, deltaTime);
    }

    /// <summary>True when the contact cooldown has run out, so the next touch may land.</summary>
    public bool CanHit => _contactCooldown <= 0f;

    /// <summary>Starts the cooldown after a hit landed.</summary>
    public void NoteHit() => _contactCooldown = SandwormConfig.ContactCooldownSeconds;

    /// <summary>
    /// Advances the worm: ticks its life clocks, lets the brain steer the head toward
    /// <paramref name="target"/> (null for none) over the sand <paramref name="groundAt"/> describes (surface
    /// height and whether it is sand under a world x and z), moves the head, drags the chain after it and
    /// refreshes which segments are exposed. A dying worm only plays its death (<see cref="SandwormPosture.Die"/>).
    /// </summary>
    public void Update(float deltaTime, Vector3? target, Func<float, float, (float SurfaceY, bool OnSand)> groundAt,
        Vector3 targetVelocity = default)
    {
        AnimateMirror(deltaTime);
        _contactCooldown = MathF.Max(0f, _contactCooldown - deltaTime);
        if (!IsDying)
        {
            var (surface, onSand) = groundAt(Position.X, Position.Z);
            Brain.NoteHurt(MathF.Max(0f, _healthBefore - Health) / MathF.Max(1f, MaxHealth));
            _healthBefore = Health;
            Brain.Update(deltaTime, new SandwormSenses(Position, target, surface, onSand, targetVelocity, Chain[Chain.Count - 1]));
            Position += Brain.Velocity * deltaTime;
            Facing = Brain.Heading;
        }

        PoseBody(groundAt, deltaTime);
        RefreshExposure();
        _trail?.Note(Chain, _ground, _visible, deltaTime);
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
        }

        PoseBody(groundAt, deltaTime);
        RefreshExposure();
    }

    private SandwormStance Stance => new(Phase, PhaseSeconds, Facing, SurfacePoint);

    // The chain dragged after the head, then whatever the phase, or its death, makes of the body
    private void PoseBody(Func<float, float, (float SurfaceY, bool OnSand)> groundAt, float deltaTime)
    {
        Chain.Follow(Position);
        for (var i = 0; i < Chain.Count; i++) _ground[i] = groundAt(Chain[i].X, Chain[i].Z).SurfaceY;
        if (!IsDying)
        {
            SandwormPosture.Shape(Chain, Stance, _ground, deltaTime);
            return;
        }
        SandwormPosture.Die(Chain, Facing, DeathProgress, _ground, deltaTime);
        Position = Chain.Head;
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
            if (_visible[i] && SandwormBody.Distance(Chain, i, center) <= halfExtent + 0.05f) return true;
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
            if (!_visible[i] || !SandwormBody.RayMeets(Chain, i, origin, direction, t, margin, out var at)) continue;
            t = at;
            met = true;
        }
        return met;
    }

    /// <inheritdoc />
    public override Vector3? AimPointFrom(Vector3 from)
    {
        var index = NearestDrawn(from);
        return index < 0 ? null : SandwormBody.AimAt(Chain, index, from, _ground[index]);
    }

    /// <inheritdoc />
    /// <remarks>Where the crosshair rests on it, then every segment drawn, the nearest to the crosshair first, then (on a
    /// server) where they just were.</remarks>
    public override int AimPoints(Vector3 from, Vector3 direction, Span<Vector3> into)
    {
        var count = 0;
        if (RayMeetsBody(from, direction, World.InteractionReach, 0f, out var t)) into[count++] = from + direction * t;
        var first = count;
        for (var i = 0; i < Chain.Count; i++)
            if (_visible[i]) into[count++] = SandwormBody.AimAt(Chain, i, from, _ground[i]);
        SortByAim(into[first..count], from, direction);
        if (_trail == null) return count;
        first = count;
        count = _trail.Collect(into, count);
        SortByAim(into[first..count], from, direction);
        return count;
    }

    private static void SortByAim(Span<Vector3> points, Vector3 from, Vector3 direction)
    {
        float Dot(Vector3 point) => Vector3.Dot(ChainFollow.Direction(point - from, direction), direction);
        points.Sort((a, b) => Dot(b).CompareTo(Dot(a)));
    }

    /// <inheritdoc />
    /// <remarks>A half-buried segment stands on the sand it comes out of.</remarks>
    public override float FootingAt(Vector3 point)
    {
        var index = SegmentAt(point);
        return MathF.Max(Chain[index].Y - SandwormBody.Radius(index), _ground[index]);
    }

    /// <inheritdoc />
    public override Vector3 PartAt(Vector3 point) => Chain[SegmentAt(point)];

    /// <inheritdoc />
    public override Vector3 StruckPart => Chain[_struck];

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from) => Blow(amount, NearestDrawn(from));

    /// <inheritdoc />
    public override int ScaleBlow(int amount, Vector3 from, Vector3 at) => Blow(amount, SegmentAt(at));

    // The head and the tail take the blow whole; every plated body segment between them deflects most of it, but none does
    // while the plates stand open
    private int Blow(int amount, int index)
    {
        _blows++;
        NoteBlow(Math.Max(0, index));
        if (IsOpen)
            return (int)MathF.Round(amount * (SandwormColumn.IsHelpless(Phase)
                ? SandwormStandConfig.DazedDamageFactor
                : SandwormStandConfig.OpenDamageFactor));
        return IsPlated(index) ? Math.Max(1, (int)MathF.Round(amount * PlateShare)) : amount;
    }

    private void NoteBlow(int index)
    {
        _struck = index;
        SinceStruck = 0f;
        if (IsPlated(index)) LastDeflect = Chain[index];
    }

    private bool IsPlated(int index) => !IsOpen && index > 0 && index < Chain.Count - 1;

    // The segment a point belongs to: the one a moment ago it was a point of, else the nearest drawn (the head with none)
    private int SegmentAt(Vector3 point)
    {
        var trailed = _trail?.SegmentAt(point) ?? -1;
        return trailed >= 0 ? trailed : Math.Max(0, NearestDrawn(point));
    }

    private int NearestDrawn(Vector3 from)
    {
        var best = -1;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < Chain.Count; i++)
        {
            if (!_visible[i]) continue;
            var distance = Vector3.DistanceSquared(from, SandwormBody.NearestCore(Chain, i, from));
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
            _visible[i] = SandwormBody.Top(Chain, i) > surface;
        }
    }
}
