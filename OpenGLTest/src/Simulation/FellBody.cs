using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Core;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation;

/// <summary>
/// GL-free rigid body for a felled tree: the tree's blocks are point masses (their centers) held in
/// one rigid shape that falls under gravity, tumbles, hits the terrain and settles. Optionally it
/// starts pinned to the stump by a hinge at the cut (<c>hinged</c>), which is what makes a
/// standing tree tip over its base like a felled trunk: it turns only around the tip axis, never
/// slower than the feller's shove unless wood is holding it up (<see cref="HeldUp"/>), and its
/// soft blocks (leaves) and its butt (what is within
/// <see cref="SimulationConfig.TreeFellButtRadius"/> of the pin) hold nothing up. The pin lets go
/// once the tree has leaned past <see cref="SimulationConfig.TreeHingeReleaseRadians"/> or the
/// owner calls <see cref="Unpin"/>, and from then on the base kicks free like a real fall. Without the pin (a limb, a branch set) the body just drops and tumbles. The
/// terrain is a solid-cell query; a block collides through the lowest point of its cell, with
/// impulse contacts (restitution and friction) and a positional correction. Fixed substeps, main
/// thread, no GL.
/// The loops here, in <see cref="FellContacts"/>, <see cref="FellSegments"/> and <see cref="TopplingTree"/> are compiled for
/// speed at once: a tree falls a few times a session, too seldom for the runtime to optimize them on its own before a fell
/// needs it, and each long loop would be compiled again in the middle of a frame (see <see cref="Interaction.FellWarmUp"/>).
/// </summary>
internal sealed class FellBody
{
    internal const float Step = 1f / 120f;
    private const int MaxStepsPerUpdate = 12;
    private const int SolverIterations = 8;
    // The skin that keeps a resting body from flickering in and out of contact
    private const float ContactSkin = 0.02f;
    private const float PenetrationSlop = 0.005f;
    private const int MaxClimbCells = 6;
    // A point sunk deeper than this below the top of its solid column is inside a wall (a
    // neighboring trunk, a cliff face), not resting on ground: lifting the whole body out of it
    // would launch the tree up the wall, so it gives no contact (it can still break the tree)
    private const float MaxGroundDepth = 1f;
    // A point that was clear of the ground one substep and is deeper than this the next did not
    // land on it (no fall is that fast): it ran into the side of a wall (a neighboring trunk's top
    // block), and lifting it onto the wall would carry the tree up
    private const float SideEntryDepth = 0.3f;
    // A contact the tip (at 1 rad/s) moves down slower than this is not in its way
    private const float PropSink = 0.01f;
    private static readonly Vector3 Up = Vector3.UnitY;
    private readonly Func<int, int, int, bool> _isSolid;
    private readonly Vector3[] _offsets;
    private readonly Vector3[] _contactOffsets;
    // Each contact point's world position at build time, before any motion
    private readonly Vector3[] _contactStart;
    // Where each of those points is in the arrays, built by the first piece that breaks off and shared by the rest
    private Dictionary<Vector3, int>? _contactAt;
    private readonly int[] _contactOwner;
    // A point that was already inside a solid cell when the tree was cut (the hillside beside its
    // base, a neighbor's branch beside its crown), or that ran into the side of one, touches
    // nothing until it has left the solid: pushing the body out of what it grew into is what
    // launched trees into the air
    private readonly bool[] _embedded;
    // Whether each point was in (or within the skin of) solid the last time it was looked at; a
    // point not looked at yet counts as touching, so its first sight is never a side entry
    private readonly bool[] _wasTouching;
    // Per contact point: its block is soft (a leaf) and gives way under a pinned tree
    private readonly bool[] _soft;
    // Per block, the speed it breaks off at; null for TreeFellDetachSpeed throughout
    private readonly IReadOnlyList<float>? _detachSpeeds;
    private readonly Vector3 _tipAxis;
    private readonly float _invMass;
    private readonly Matrix4x4 _invInertiaBody;
    private readonly Vector3 _hingeLocal;
    private readonly Vector3 _hingeWorld;
    private readonly Vector3 _crownLocal;
    // Contact scratch, refilled every substep
    private readonly List<(Vector3 Lever, float Depth, int Index)> _contacts = [];
    private readonly List<ContactSolve> _solve = [];
    private readonly List<int> _impacts = [];
    private float _accumulator;
    private float _restTimer;

    /// <summary>Where the body's center of mass was when it was built.</summary>
    public Vector3 StartCenter { get; }

    /// <summary>The center of mass now.</summary>
    public Vector3 Center { get; private set; }

    /// <summary>The body's rotation now (from its shape at build time).</summary>
    public Quaternion Rotation { get; private set; } = Quaternion.Identity;

    /// <summary>True while the pin to the stump still holds.</summary>
    public bool Hinged { get; private set; }

    /// <summary>True once the body has stopped moving (or its time ran out) and is frozen.</summary>
    public bool AtRest { get; private set; }

    /// <summary>Seconds simulated so far.</summary>
    public float Elapsed { get; private set; }

    /// <summary>The fastest downward speed a block hit the ground with during the last
    /// <see cref="Advance"/>; 0 if nothing hit.</summary>
    public float LastImpactSpeed { get; private set; }

    private Vector3 _velocity;
    private Vector3 _angular;

    /// <summary>The blocks (by index) that hit the ground, or ran into a wall, faster than
    /// they hold together at (<see cref="SimulationConfig.TreeFellDetachSpeed"/> unless told otherwise) during the last <see cref="Advance"/>, and
    /// the blocks that held the pinned tree up at any speed.</summary>
    public IReadOnlyList<int> HardImpacts => _impacts;

    /// <summary>True when, during the last <see cref="Advance"/>, wood on the ground held the pinned
    /// tree up short of the feller's shove; those blocks are in <see cref="HardImpacts"/>. The owner
    /// breaks them loose, or lets go of the stump (<see cref="Unpin"/>) when nothing can break.</summary>
    public bool HeldUp { get; private set; }

    /// <summary>Lets go of the stump: the body carries on free.</summary>
    public void Unpin() => Hinged = false;

    /// <param name="centers">World-space block centers.</param>
    /// <param name="masses">One mass per center (leaves are light).</param>
    /// <param name="contactPoints">Per block, the world-space points that touch the ground (see <see cref="FellContacts"/>).</param>
    /// <param name="pivot">The cut: the world point the pin holds.</param>
    /// <param name="tipAxis">The axis the tree tips around when pinned, or tumbles around when free.</param>
    /// <param name="hinged">Whether the body starts pinned to the stump at <paramref name="pivot"/>.</param>
    /// <param name="isSolid">Whether a world cell stops the body.</param>
    /// <param name="inherit">A body this one is split from: it carries on from that body's pose and
    /// motion with only these blocks, so nothing jumps when a piece breaks off. It keeps the pin
    /// only when <paramref name="hinged"/> and the parent still had it.</param>
    /// <param name="soft">Per block, whether it is soft (a leaf): while the pin holds it touches
    /// nothing, so a canopy brushing the ground cannot hold the trunk up. None when omitted.</param>
    /// <param name="detachSpeeds">Per block, the impact speed it breaks off at;
    /// <see cref="SimulationConfig.TreeFellDetachSpeed"/> for all when omitted.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public FellBody(IReadOnlyList<Vector3> centers, IReadOnlyList<float> masses, IReadOnlyList<Vector3[]> contactPoints, Vector3 pivot, Vector3 tipAxis,
        bool hinged, Func<int, int, int, bool> isSolid, FellBody? inherit = null, IReadOnlyList<bool>? soft = null,
        IReadOnlyList<float>? detachSpeeds = null)
    {
        _isSolid = isSolid;
        _detachSpeeds = detachSpeeds;
        _tipAxis = tipAxis;
        var total = 0f;
        var sum = Vector3.Zero;
        for (var i = 0; i < centers.Count; i++)
        {
            total += masses[i];
            sum += centers[i] * masses[i];
        }
        StartCenter = Center = sum / Math.Max(total, 1e-4f);
        _invMass = 1f / Math.Max(total, 1e-4f);

        // Inertia of the point masses, plus the cube each block really is (m/6 per axis)
        _offsets = new Vector3[centers.Count];
        float xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
        for (var i = 0; i < centers.Count; i++)
        {
            var r = _offsets[i] = centers[i] - Center;
            var m = masses[i];
            xx += m * (r.Y * r.Y + r.Z * r.Z + 1f / 6f);
            yy += m * (r.X * r.X + r.Z * r.Z + 1f / 6f);
            zz += m * (r.X * r.X + r.Y * r.Y + 1f / 6f);
            xy -= m * r.X * r.Y;
            xz -= m * r.X * r.Z;
            yz -= m * r.Y * r.Z;
        }
        var reach = 0f;
        foreach (var offset in _offsets)
            reach = MathF.Max(reach, offset.Length());
        Radius = reach + 1f;
        var inertia = new Matrix4x4(xx, xy, xz, 0, xy, yy, yz, 0, xz, yz, zz, 0, 0, 0, 0, 1);
        _invInertiaBody = Matrix4x4.Invert(inertia, out var inverse) ? inverse : Matrix4x4.Identity;

        var contactCount = 0;
        foreach (var points in contactPoints) contactCount += points.Length;
        _contactOffsets = new Vector3[contactCount];
        _contactStart = new Vector3[contactCount];
        _contactOwner = new int[contactCount];
        _embedded = new bool[contactCount];
        _wasTouching = new bool[contactCount];
        Array.Fill(_wasTouching, true);
        _soft = new bool[contactCount];
        var at = 0;
        for (var i = 0; i < contactPoints.Count; i++)
        {
            foreach (var point in contactPoints[i])
            {
                _contactStart[at] = point;
                _contactOffsets[at] = point - Center;
                _soft[at] = soft != null && soft[i];
                _contactOwner[at++] = i;
            }
        }
        MarkEmbedded(inherit);

        _hingeWorld = pivot;
        _hingeLocal = pivot - Center;
        _crownLocal = Center - pivot;
        Hinged = hinged;

        // A small shove toward the fall direction: a pinned tree would otherwise balance on its
        // base, and a loose branch tips a little as it drops
        if (inherit == null)
        {
            _angular = tipAxis * SimulationConfig.TreeFellKickRadiansPerSecond;
            return;
        }

        Rotation = inherit.Rotation;
        Center = inherit.Center + Vector3.Transform(StartCenter - inherit.StartCenter, inherit.Rotation);
        _angular = inherit._angular;
        _velocity = inherit._velocity + Vector3.Cross(inherit._angular, Center - inherit.Center);
        // A broken-off piece drops free; the rest of the tree keeps the pin it still had
        Hinged = hinged && inherit.Hinged;
        Elapsed = inherit.Elapsed;
    }

    // A new body marks the points sunk into solid in the standing pose; a piece split off a body
    // keeps its parent's marks, since its points may be legitimately pressed into the ground now
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void MarkEmbedded(FellBody? inherit)
    {
        if (inherit == null)
        {
            for (var i = 0; i < _contactStart.Length; i++)
                _embedded[i] = DepthIntoGround(_contactStart[i]) > PenetrationSlop;
            return;
        }

        var parentAt = inherit._contactAt ??= IndexContacts(inherit._contactStart);
        for (var i = 0; i < _contactStart.Length; i++)
            if (parentAt.TryGetValue(_contactStart[i], out var was))
                (_embedded[i], _wasTouching[i]) = (inherit._embedded[was], inherit._wasTouching[was]);
    }

    private static Dictionary<Vector3, int> IndexContacts(Vector3[] points)
    {
        var at = new Dictionary<Vector3, int>(points.Length);
        for (var i = 0; i < points.Length; i++)
            at[points[i]] = i;
        return at;
    }

    /// <summary>The farthest any block center is from <see cref="Center"/>, plus a block: a sphere
    /// around the center that holds the whole body in any pose.</summary>
    public float Radius { get; }

    /// <summary>How fast the body's material moves at the world point <paramref name="point"/> now.</summary>
    public Vector3 VelocityAt(Vector3 point) => _velocity + Vector3.Cross(_angular, point - Center);

    /// <summary>World position of block <paramref name="index"/>'s center now.</summary>
    public Vector3 PointNow(int index) => Center + Vector3.Transform(_offsets[index], Rotation);

    /// <summary>Model matrix for a mesh whose vertices are world positions at build time minus
    /// <paramref name="pivot"/> (row-vector convention: rotate, then translate).</summary>
    public Matrix4x4 ModelFor(Vector3 pivot) =>
        Matrix4x4.CreateFromQuaternion(Rotation)
        * Matrix4x4.CreateTranslation(Center + Vector3.Transform(pivot - StartCenter, Rotation));

    /// <summary>
    /// Throws a piece that just broke off a little away from <paramref name="from"/> and turns it, each piece its own
    /// way, so the wood comes apart instead of lying on in one line. A function of where the piece stood, never of
    /// chance: a server and its clients scatter it alike.
    /// </summary>
    public void Scatter(Vector3 from)
    {
        var (x, y, z) = ((int)MathF.Floor(StartCenter.X), (int)MathF.Floor(StartCenter.Y), (int)MathF.Floor(StartCenter.Z));
        var turn = MathF.Tau * SplitMix64.Unit(SplitMix64.Hash(x, y, z), 0);
        var side = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
        _velocity += (Center - from).NormalizeHorizontalOr(side) * SimulationConfig.TreeFellScatterSpeed;
        _angular += side * SimulationConfig.TreeFellScatterSpin;
    }

    /// <summary>Stops the body where it lies.</summary>
    public void Freeze()
    {
        AtRest = true;
        _velocity = Vector3.Zero;
        _angular = Vector3.Zero;
    }

    /// <summary>Advances the simulation by <paramref name="deltaTime"/> in fixed substeps.</summary>
    public void Advance(float deltaTime)
    {
        LastImpactSpeed = 0f;
        HeldUp = false;
        _impacts.Clear();
        if (AtRest) return;

        _accumulator += MathF.Min(deltaTime, Step * MaxStepsPerUpdate);
        while (_accumulator >= Step && !AtRest)
        {
            _accumulator -= Step;
            Substep(Step);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Substep(float dt)
    {
        Elapsed += dt;
        _velocity.Y -= BodyMotion.Gravity * dt;

        FindContacts();
        PrepareContacts();
        for (var i = 0; i < SolverIterations; i++)
        {
            if (Hinged) SolveHinge();
            SolveContacts();
        }
        if (Hinged) DriveTip();
        // Nothing loose climbs faster than a landing block rebounds: a light piece flung off the far side of the swing,
        // or vaulting over a neighboring trunk it ran into, would otherwise carry the whole tree's speed upward
        else _velocity.Y = MathF.Min(_velocity.Y, SimulationConfig.TreeFellMaxReboundSpeed);

        Center += _velocity * dt;
        Rotation = Quaternion.Normalize(Rotation + Quaternion.Multiply(new Quaternion(_angular, 0f) * Rotation, 0.5f * dt));
        _velocity *= 1f - SimulationConfig.TreeFellLinearDamping * dt;
        _angular *= 1f - SimulationConfig.TreeFellAngularDamping * dt;

        if (Hinged)
        {
            Center += _hingeWorld - (Center + Vector3.Transform(_hingeLocal, Rotation));
            ReleaseHingeWhenTipped();
        }
        Depenetrate(dt);
        SettleWhenStill(dt);
    }

    // The pinned tree turns only around the tip axis, toward the fall, and never slower than the
    // feller's shove: a lopsided crown cannot pull it over sideways or backward. Wood that holds it
    // up short of that is a hard impact and is reported (HeldUp)
    private void DriveTip()
    {
        var toPin = Vector3.Transform(_hingeLocal, Rotation);
        var rate = Vector3.Dot(_angular, _tipAxis);
        if (rate < SimulationConfig.TreeFellKickRadiansPerSecond)
        {
            if (NoteProps(toPin)) HeldUp = true;
            else rate = SimulationConfig.TreeFellKickRadiansPerSecond;
        }

        _angular = _tipAxis * rate;
        _velocity = -Vector3.Cross(_angular, toPin);
    }

    // Marks every block whose contact the tip would press into the ground as a hard impact;
    // false when nothing is in the way (the base resting on the stump turns in place)
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool NoteProps(Vector3 toPin)
    {
        var any = false;
        foreach (var (lever, _, index) in _contacts)
        {
            if (Vector3.Cross(_tipAxis, lever - toPin).Y > -PropSink) continue;
            any = true;
            if (!_impacts.Contains(index))
                _impacts.Add(index);
        }
        return any;
    }

    // The pin holds until the tree is nearly flat: then the stump lets go and the body settles
    private void ReleaseHingeWhenTipped()
    {
        var crown = Vector3.Transform(_crownLocal, Rotation);
        var length = crown.Length();
        if (length < 1e-4f) return;
        if (MathF.Acos(Math.Clamp(crown.Y / length, -1f, 1f)) > SimulationConfig.TreeHingeReleaseRadians)
            Hinged = false;
    }

    private bool IsStill()
    {
        var limit = SimulationConfig.TreeFellRestSpeed * SimulationConfig.TreeFellRestSpeed;
        return _velocity.LengthSquared() < limit && _angular.LengthSquared() < limit;
    }

    private void SettleWhenStill(float dt)
    {
        var still = IsStill() && _contacts.Count > 0 && !Hinged;
        _restTimer = still ? _restTimer + dt : 0f;
        if (_restTimer < SimulationConfig.TreeFellRestHoldSeconds && Elapsed < SimulationConfig.TreeFellMaxSimSeconds)
            return;

        Freeze();
    }

    /// <summary>Every contact point that is in (or within the skin of) a solid cell near its top;
    /// a point deep inside a wall is no contact, but a fast one is a hard impact. A soft point of a
    /// pinned tree is no contact either, nor is its butt (the pin is what holds that), and what
    /// they sank into stays crushed under them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void FindContacts()
    {
        _contacts.Clear();
        var toPin = Vector3.Transform(_hingeLocal, Rotation);
        var butt = SimulationConfig.TreeFellButtRadius * SimulationConfig.TreeFellButtRadius;
        for (var i = 0; i < _contactOffsets.Length; i++)
        {
            var lever = Vector3.Transform(_contactOffsets[i], Rotation);
            var point = Center + lever;
            var depth = DepthIntoGround(point);
            var cameFromClear = !_wasTouching[i];
            _wasTouching[i] = depth > -ContactSkin;
            if (Hinged && (_soft[i] || (lever - toPin).LengthSquared() < butt))
            {
                // A leaf holds nothing up, but coming down on the ground it still breaks its branch
                if (_soft[i] && cameFromClear && _wasTouching[i])
                    NoteImpact(VelocityAt(point).Length(), _contactOwner[i]);
                _embedded[i] = depth > PenetrationSlop;
                continue;
            }
            if (_embedded[i])
            {
                _embedded[i] = depth > 0f;
                continue;
            }
            if (cameFromClear && depth > SideEntryDepth)
            {
                _embedded[i] = true;
                NoteImpact(VelocityAt(point).Length(), _contactOwner[i]);
                continue;
            }
            if (depth > MaxGroundDepth)
            {
                NoteImpact(VelocityAt(point).Length(), _contactOwner[i]);
                continue;
            }
            if (depth > -ContactSkin)
                _contacts.Add((lever, depth, _contactOwner[i]));
        }
    }

    private void NoteImpact(float speed, int index)
    {
        if (speed >= (_detachSpeeds?[index] ?? SimulationConfig.TreeFellDetachSpeed) && !_impacts.Contains(index))
            _impacts.Add(index);
    }

    /// <summary>How far above the surface of the solid column holding <paramref name="point"/> the
    /// point sits (negative: above, down to the skin; positive: sunk in); -1 when there is no ground.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private float DepthIntoGround(Vector3 point)
    {
        var below = point - new Vector3(0f, ContactSkin, 0f);
        int x = (int)MathF.Floor(below.X), z = (int)MathF.Floor(below.Z);
        var y = (int)MathF.Floor(below.Y);
        if (!_isSolid(x, y, z)) return -1f;
        for (var climb = 0; climb < MaxClimbCells && _isSolid(x, y + 1, z); climb++)
            y++;
        return y + 1 - point.Y;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void SolveHinge()
    {
        var r = Vector3.Transform(_hingeLocal, Rotation);
        var pointVelocity = _velocity + Vector3.Cross(_angular, r);
        // The 3x3 effective mass of the pin, built column by column from unit impulses
        var kx = Vector3.UnitX * _invMass + Vector3.Cross(ApplyInvInertia(Vector3.Cross(r, Vector3.UnitX)), r);
        var ky = Vector3.UnitY * _invMass + Vector3.Cross(ApplyInvInertia(Vector3.Cross(r, Vector3.UnitY)), r);
        var kz = Vector3.UnitZ * _invMass + Vector3.Cross(ApplyInvInertia(Vector3.Cross(r, Vector3.UnitZ)), r);
        var k = new Matrix4x4(kx.X, kx.Y, kx.Z, 0, ky.X, ky.Y, ky.Z, 0, kz.X, kz.Y, kz.Z, 0, 0, 0, 0, 1);
        if (!Matrix4x4.Invert(k, out var inverse)) return;

        var impulse = Vector3.TransformNormal(-pointVelocity, inverse);
        ApplyImpulse(impulse, r);
    }

    // Before the solver iterations: each contact's rebound target from the speed it came in at, and
    // its accumulated impulses cleared
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PrepareContacts()
    {
        _solve.Clear();
        foreach (var (lever, _, index) in _contacts)
        {
            var approach = (_velocity + Vector3.Cross(_angular, lever)).Y;
            if (approach < 0f)
            {
                LastImpactSpeed = MathF.Max(LastImpactSpeed, -approach);
                NoteImpact(-approach, index);
            }
            // A tall tree's crown lands many times faster than a short one's: the rebound is capped,
            // since wood that hits that hard crushes instead of springing back
            var rebound = -approach > SimulationConfig.TreeFellBounceSpeed
                ? MathF.Min(-approach * SimulationConfig.TreeFellBounce, SimulationConfig.TreeFellMaxReboundSpeed)
                : 0f;
            _solve.Add(new ContactSolve { Rebound = rebound });
        }
    }

    // Sequential impulses with each contact's push accumulated over the iterations and kept
    // non-negative, so a later iteration can take back what an earlier one overshot: solved one
    // contact at a time without that, a body landing fast on many contacts left the ground faster
    // than it hit it
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void SolveContacts()
    {
        for (var c = 0; c < _contacts.Count; c++)
        {
            var lever = _contacts[c].Lever;
            ref var solve = ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_solve)[c];
            var approach = (_velocity + Vector3.Cross(_angular, lever)).Y;
            var normalMass = EffectiveMass(lever, Up);
            var previous = solve.Normal;
            solve.Normal = MathF.Max(0f, previous + (solve.Rebound - approach) / normalMass);
            ApplyImpulse(Up * (solve.Normal - previous), lever);

            var slide = _velocity + Vector3.Cross(_angular, lever);
            slide.Y = 0f;
            var speed = slide.Length();
            if (speed < 1e-4f) continue;
            var along = slide / speed;
            var limit = SimulationConfig.TreeFellFriction * solve.Normal;
            var friction = MathF.Min(speed / EffectiveMass(lever, along), MathF.Max(0f, limit - solve.Friction));
            solve.Friction += friction;
            ApplyImpulse(-along * friction, lever);
        }
    }

    private struct ContactSolve
    {
        public float Rebound;
        public float Normal;
        public float Friction;
    }

    // Eases the whole body out of the ground by its deepest sunk block, never faster than
    // TreeFellDepenetrateSpeed: the contact impulses already stop a real landing, so this only
    // mops up the last sink, and no contact can teleport the tree upward
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Depenetrate(float dt)
    {
        FindContacts();
        var deepest = 0f;
        foreach (var (_, depth, _) in _contacts)
            deepest = MathF.Max(deepest, depth);
        if (deepest > PenetrationSlop)
            Center += new Vector3(0f, MathF.Min((deepest - PenetrationSlop) * 0.9f, SimulationConfig.TreeFellDepenetrateSpeed * dt), 0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private float EffectiveMass(Vector3 lever, Vector3 direction) =>
        _invMass + Vector3.Dot(direction, Vector3.Cross(ApplyInvInertia(Vector3.Cross(lever, direction)), lever));

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ApplyImpulse(Vector3 impulse, Vector3 lever)
    {
        _velocity += impulse * _invMass;
        _angular += ApplyInvInertia(Vector3.Cross(lever, impulse));
    }

    // World-space inverse inertia applied to a vector: R * invI_body * R^T
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Vector3 ApplyInvInertia(Vector3 v)
    {
        var body = Vector3.Transform(v, Quaternion.Conjugate(Rotation));
        return Vector3.Transform(Vector3.TransformNormal(body, _invInertiaBody), Rotation);
    }
}
