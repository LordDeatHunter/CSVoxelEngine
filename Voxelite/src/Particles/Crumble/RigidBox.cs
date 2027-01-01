using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// A small rigid box tumbling through the terrain: gravity, bounces that lose energy, friction, and turning about its own
/// inertia, so it topples off a corner onto a side by itself. It touches the solid boxes round it (<see cref="SolidBox"/>)
/// with its corners, and with the edges of the terrain where one pokes into its side; each touch is an impulse, and
/// whatever still overlaps after a step is moved out. It does not touch other boxes. GL-free, no state beyond its own.
/// </summary>
internal sealed class RigidBox(Vector3 center, Vector3 half)
{
    private const int Iterations = 6;
    private const int MaxContacts = 24;
    // Slower than this, on a flat side, the box is lying still
    private const float RestSpeed = 0.35f;
    private const float RestSpin = 0.7f;
    private const float RestSeconds = 0.05f;
    private const float FlatCosine = 0.995f;

    private struct Contact
    {
        internal Vector3 Arm, Normal, Sliding;
        internal float Depth, Rebound, Pushed, Mass;
    }

    internal Vector3 Center { get; private set; } = center;
    internal Quaternion Rotation { get; private set; } = Quaternion.Identity;
    internal Vector3 Half { get; } = half;
    internal Vector3 Velocity { get; set; }
    /// <summary>The turn about each world axis, in radians per second.</summary>
    internal Vector3 Spin { get; set; }

    /// <summary>Whether the last step touched anything.</summary>
    internal bool Touching { get; private set; }

    /// <summary>Whether the box lies still on a flat side; it does not move again until <see cref="Wake"/>.</summary>
    internal bool AtRest { get; private set; }

    // The inverse inertia about the box's own axes, for a mass of 1
    private readonly Vector3 _inverseInertia = new(
        3f / (half.Y * half.Y + half.Z * half.Z),
        3f / (half.X * half.X + half.Z * half.Z),
        3f / (half.X * half.X + half.Y * half.Y));
    private float _still;

    internal void Wake() => AtRest = false;

    /// <summary>The half extents of the upright box round it.</summary>
    internal Vector3 Reach
    {
        get
        {
            var x = Vector3.Abs(Vector3.Transform(new Vector3(Half.X, 0f, 0f), Rotation));
            var y = Vector3.Abs(Vector3.Transform(new Vector3(0f, Half.Y, 0f), Rotation));
            var z = Vector3.Abs(Vector3.Transform(new Vector3(0f, 0f, Half.Z), Rotation));
            return x + y + z;
        }
    }

    /// <summary>Moves the box on by <paramref name="deltaTime"/> among <paramref name="solids"/>, which must hold every
    /// solid box within its way.</summary>
    internal void Step(float deltaTime, List<SolidBox> solids, bool submerged)
    {
        if (AtRest) return;
        var velocity = Velocity;
        velocity.Y = BodyMotion.SinkOrFall(velocity.Y, submerged, deltaTime);
        if (submerged)
        {
            BodyMotion.DragInWater(ref velocity, deltaTime);
            Spin *= MathF.Exp(-BodyMotion.WaterFriction * deltaTime);
        }
        Velocity = velocity;

        Center += Velocity * deltaTime;
        var turn = Spin.Length() * deltaTime;
        if (turn > 1e-6f)
            Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(Spin), turn) * Rotation);

        Span<Contact> contacts = stackalloc Contact[MaxContacts];
        var count = Touch(solids, contacts);
        Touching = count > 0;
        if (Touching)
        {
            Solve(contacts[..count]);
            Spin *= MathF.Exp(-CrumbleConfig.GroundSpinDrag * deltaTime);
        }
        Settle(deltaTime);
    }

    // Falls asleep once it has lain still on a flat side for a moment
    private void Settle(float deltaTime)
    {
        var up = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(Rotation));
        var flat = MathF.Max(MathF.Abs(up.X), MathF.Max(MathF.Abs(up.Y), MathF.Abs(up.Z))) > FlatCosine;
        _still = Touching && flat && Velocity.Length() < RestSpeed && Spin.Length() < RestSpin ? _still + deltaTime : 0f;
        if (_still < RestSeconds) return;
        AtRest = true;
        Velocity = Spin = Vector3.Zero;
    }

    private Vector3 TurnedBy(Vector3 impulseTorque) => Vector3.Transform(
        Vector3.Transform(impulseTorque, Quaternion.Conjugate(Rotation)) * _inverseInertia, Rotation);

    private int Touch(List<SolidBox> solids, Span<Contact> contacts)
    {
        var count = 0;
        var reach = Reach;
        Vector3 low = Center - reach, high = Center + reach;
        Span<Vector3> corners = stackalloc Vector3[8];
        for (var i = 0; i < 8; i++)
            corners[i] = Vector3.Transform(new Vector3((i & 1) == 0 ? -Half.X : Half.X, (i & 2) == 0 ? -Half.Y : Half.Y,
                (i & 4) == 0 ? -Half.Z : Half.Z), Rotation);

        foreach (var solid in solids)
        {
            if (high.X <= solid.Min.X || high.Y <= solid.Min.Y || high.Z <= solid.Min.Z
                || low.X >= solid.Max.X || low.Y >= solid.Max.Y || low.Z >= solid.Max.Z) continue;
            foreach (var arm in corners)
            {
                if (count == contacts.Length) return count;
                if (solid.Contains(Center + arm) && TryWayOut(solid, Center + arm, out var normal, out var depth))
                    contacts[count++] = Meet(arm, normal, depth);
            }
            count = TouchEdges(solid, contacts, count);
        }
        return count;
    }

    // The open side a corner inside the solid box came in by: the nearest of those the box's middle is beyond
    private bool TryWayOut(in SolidBox solid, Vector3 corner, out Vector3 normal, out float depth)
    {
        normal = default;
        depth = float.MaxValue;
        for (var side = 0; side < 6; side++)
        {
            if ((solid.Open & (1 << side)) == 0 || solid.Beyond(Center, side) <= 0f) continue;
            var sunk = -solid.Beyond(corner, side);
            if (sunk >= depth) continue;
            depth = sunk;
            normal = Chunks.Chunk.CubeFaces[side].normal;
        }
        return depth < float.MaxValue;
    }

    // The terrain's own open edges poking into the box between its corners (a piece lying over a ledge)
    private int TouchEdges(in SolidBox solid, Span<Contact> contacts, int count)
    {
        var inverse = Quaternion.Conjugate(Rotation);
        for (var axis = 0; axis < 3; axis++)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3;
            for (var edge = 0; edge < 4; edge++)
            {
                if (count == contacts.Length) return count;
                int sideU = SideOf(u, (edge & 1) != 0), sideV = SideOf(v, (edge & 2) != 0);
                if ((solid.Open & (1 << sideU)) == 0 || (solid.Open & (1 << sideV)) == 0) continue;
                Vector3 point = default;
                point[axis] = Math.Clamp(Center[axis], solid.Min[axis], solid.Max[axis]);
                point[u] = (edge & 1) != 0 ? solid.Max[u] : solid.Min[u];
                point[v] = (edge & 2) != 0 ? solid.Max[v] : solid.Min[v];
                var arm = point - Center;
                var local = Vector3.Transform(arm, inverse);
                var inside = Half - Vector3.Abs(local);
                if (inside.X <= 0f || inside.Y <= 0f || inside.Z <= 0f) continue;

                // Out through the box's nearest side that turns it away from the solid
                var outward = Chunks.Chunk.CubeFaces[sideU].normal + Chunks.Chunk.CubeFaces[sideV].normal;
                var depth = float.MaxValue;
                Vector3 normal = default;
                for (var i = 0; i < 3; i++)
                {
                    Vector3 toward = default;
                    toward[i] = local[i] > 0f ? -1f : 1f;
                    toward = Vector3.Transform(toward, Rotation);
                    if (inside[i] >= depth || Vector3.Dot(toward, outward) <= 0.1f) continue;
                    (depth, normal) = (inside[i], toward);
                }
                if (depth < float.MaxValue) contacts[count++] = Meet(arm, normal, depth);
            }
        }
        return count;
    }

    private static int SideOf(int axis, bool positive) => axis switch
    {
        0 => positive ? 3 : 2,
        1 => positive ? 4 : 5,
        _ => positive ? 1 : 0,
    };

    private Contact Meet(Vector3 arm, Vector3 normal, float depth)
    {
        var into = -Vector3.Dot(Velocity + Vector3.Cross(Spin, arm), normal);
        return new Contact
        {
            Arm = arm, Normal = normal, Depth = depth, Mass = MassAlong(arm, normal),
            Rebound = BodyMotion.Bounce(into, absorbed: false, CrumbleConfig.BounceMinSpeed, CrumbleConfig.Restitution),
        };
    }

    // How much impulse along the direction changes the speed of the point by one
    private float MassAlong(Vector3 arm, Vector3 direction) =>
        1f / (1f + Vector3.Dot(Vector3.Cross(TurnedBy(Vector3.Cross(arm, direction)), arm), direction));

    private void Push(Vector3 arm, Vector3 impulse)
    {
        Velocity += impulse;
        Spin += TurnedBy(Vector3.Cross(arm, impulse));
    }

    private void Solve(Span<Contact> contacts)
    {
        for (var pass = 0; pass < Iterations; pass++)
            foreach (ref var contact in contacts)
            {
                var speed = Vector3.Dot(Velocity + Vector3.Cross(Spin, contact.Arm), contact.Normal);
                var pushed = MathF.Max(0f, contact.Pushed + (contact.Rebound - speed) * contact.Mass);
                Push(contact.Arm, contact.Normal * (pushed - contact.Pushed));
                contact.Pushed = pushed;

                // Friction: stops the point's slide, by at most its share of the push
                var slide = Velocity + Vector3.Cross(Spin, contact.Arm);
                slide -= contact.Normal * Vector3.Dot(slide, contact.Normal);
                var slideSpeed = slide.Length();
                if (slideSpeed < 1e-5f) continue;
                var sliding = contact.Sliding - slide * MassAlong(contact.Arm, slide / slideSpeed);
                var most = CrumbleConfig.Friction * contact.Pushed;
                if (sliding.Length() > most) sliding *= most / sliding.Length();
                Push(contact.Arm, sliding - contact.Sliding);
                contact.Sliding = sliding;
            }

        // Then out of whatever it still overlaps
        var moved = Vector3.Zero;
        foreach (ref var contact in contacts)
        {
            var left = contact.Depth - Vector3.Dot(moved, contact.Normal);
            if (left > 0f) moved += contact.Normal * left;
        }
        Center += moved;
    }
}
