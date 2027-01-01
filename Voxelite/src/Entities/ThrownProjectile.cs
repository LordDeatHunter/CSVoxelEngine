using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Entities;

public sealed class ThrownProjectile
{
    public const float HalfExtent = 0.15f;
    /// <summary>Downward acceleration of every thrown projectile: the shared loose-body gravity
    /// (<see cref="BodyMotion.Gravity"/>), which the goblin aim solver uses too.</summary>
    public const float Gravity = BodyMotion.Gravity;

    public ushort ItemId { get; }

    /// <summary>The <c>PlayerContext.PlayerId</c> of the multiplayer player who threw it, or 0 (a mob's missile, a
    /// singleplayer throw): the server sends it with the projectile so the thrower's client, which draws its own copy,
    /// skips the server's.</summary>
    public int ThrowerId { get; init; }

    /// <summary>On a connected client, the sequence id of the <c>Throw</c> intent a cosmetic copy predicted (0 elsewhere):
    /// a refusal of that intent takes the copy out of the air.</summary>
    public int IntentSeq { get; set; }

    /// <summary>Whether a bow shot it at a full draw (<see cref="Interaction.BowShot.Critical"/>). Sent to clients with the
    /// projectile.</summary>
    public bool Critical { get; init; }

    /// <summary>How far the bow that shot it was drawn, 0..1, which its trail grows with
    /// (<see cref="Particles.Sprites.ChargedShotTrails"/>); 0 for a throw or a mob's missile, which leave none. Sent to
    /// clients with the projectile.</summary>
    public float Draw { get; init; }

    /// <summary>The bow item that shot it, or 0 when it is not known. Never sent: a client reads it off the hands of the
    /// player who shot as the arrow first appears (<see cref="Networking.Client.ClientMirror"/>).</summary>
    public ushort BowId { get; init; }

    /// <summary>Whether a bow shot it (rather than a hand throwing it): a shot arrow that strikes a mob is spent in the
    /// wound instead of staying in the body to be picked back up.</summary>
    public bool Shot { get; init; }

    /// <summary>The arrows it was shot together with, or null for a projectile that flies alone.</summary>
    internal ArrowVolley? Volley { get; init; }

    /// <summary>Whether it stands for no item of its own (the further arrows of a volley that spent one unit of ammo): it
    /// strikes like any other but is gone where it lands, and a save does not keep it.</summary>
    public bool Conjured { get; init; }

    /// <summary>The player whose hit it is where it strikes, or null when no one is credited. Authoritative only.</summary>
    internal PlayerHealth? Striker { get; init; }

    /// <summary>The temporary webs a webshot bow's arrow strings where it strikes, or null for any other projectile.
    /// Authoritative only: a client's copy never strings any (the server's webs reach it as cells).</summary>
    public WebShot? Webs { get; init; }

    /// <summary>Whether this is a bow's ordinary arrow, with no effect of its own to carry in: a stone body
    /// (<see cref="EntityType.ArrowProof"/>) turns it aside. A webshot's arrow, a thrown javelin and a mob's missile are not.</summary>
    public bool IsPlainArrow => Shot && Webs == null;

    public Vector3 Position { get; private set; }
    /// <summary>Where the projectile was launched from: a mob it hits is shoved away from here.</summary>
    public Vector3 Origin { get; }
    public float BaseDamage { get; }
    public float Charge01 { get; }
    private Vector3 _velocity;
    private readonly float _gravityScale;

    /// <summary>The share of <see cref="Gravity"/> that pulls it down; sent to clients so their copies arc alike.</summary>
    public float GravityScale => _gravityScale;
    private readonly float _lifeSeconds;
    private float _age;
    // Seconds this copy has been flying, for its drawn turn only: unlike _age a snapshot never restarts it, so a
    // client's mirror spins and tumbles on evenly
    private float _flown;
    // Where in its turn a tumbling copy starts, from where and how it was launched, so a volley's bones differ
    private readonly float _tumblePhase;

    /// <summary>The projectile's velocity in blocks per second.</summary>
    public Vector3 Velocity => _velocity;

    /// <summary>How the drawn copy turns as it flies: as its item's flight model says (<see cref="Item.ThrowModel"/>),
    /// else point first for a <see cref="Item.ThrowAligned"/> item (a javelin) and spinning about the vertical for any
    /// other. Read off the item, so a client's mirror turns like the server's projectile.</summary>
    public ThrowFlight Flight => ItemRegistry.TryGet(ItemId) switch
    {
        { ThrowModel: { } model } => model.Flight,
        { ThrowAligned: true } => ThrowFlight.Point,
        _ => ThrowFlight.Spin,
    };

    /// <summary>The rotation the drawn copy has now (see <see cref="Flight"/>), before its scale and position.</summary>
    public Matrix4x4 Orientation => Flight switch
    {
        ThrowFlight.Point => AlignedRotation(_velocity),
        ThrowFlight.Tumble => TumbleRotation(_velocity, _tumblePhase + _flown * PlayerConfig.ThrowTumbleRate),
        _ => Matrix4x4.CreateRotationY(Spin),
    };

    /// <summary>
    /// The rotation that points a sprite's tip, on its (1, 1) diagonal as every blade's is, along
    /// <paramref name="velocity"/>, rolled a quarter-right so it reads from the side and from behind.
    /// Identity-like (a tip toward +X+Y) for a velocity too small to give a heading.
    /// </summary>
    public static Matrix4x4 AlignedRotation(Vector3 velocity)
    {
        if (velocity.LengthSquared() < 1e-8f) return Matrix4x4.Identity;
        var forward = Vector3.Normalize(velocity);
        var side = Vector3.Cross(Vector3.UnitY, forward);
        side = side.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(side);
        var up = Vector3.Cross(forward, side);
        // Rolled 45 degrees about the heading
        const float r = MathF.PI / 4f;
        var rolled = MathF.Cos(r) * up - MathF.Sin(r) * side;
        var normal = Vector3.Cross(forward, rolled);
        // Local x = (tip - perpendicular) / sqrt(2), local y = (tip + perpendicular) / sqrt(2), local z = the normal
        const float h = 0.70710678f;
        var x = (forward - rolled) * h;
        var y = (forward + rolled) * h;
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            normal.X, normal.Y, normal.Z, 0f,
            0f, 0f, 0f, 1f);
    }

    /// <summary>
    /// The rotation of a projectile tumbling end over end: its tip (a sprite's (1, 1) diagonal, a model's +Y) turned
    /// <paramref name="angle"/> radians from the level heading of <paramref name="velocity"/> toward the ground, so the
    /// long axis stays in the vertical plane it flies in and the leading end dips first. One with no level speed (a
    /// bone raining straight down) tumbles in the X plane.
    /// </summary>
    public static Matrix4x4 TumbleRotation(Vector3 velocity, float angle)
    {
        var level = new Vector3(velocity.X, 0f, velocity.Z);
        level = level.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(level);
        return AlignedRotation(level) * Matrix4x4.CreateFromAxisAngle(Vector3.Cross(Vector3.UnitY, level), angle);
    }

    /// <summary>The projectile's water-splash memory, stepped by the world from its center each frame
    /// (<see cref="WaterSplash.Track"/>).</summary>
    internal WaterSplashTracker Splash { get; } = new();

    /// <summary>The id the projectile is drawn as: the block cube its item names (<see cref="Item.ThrowBlockId"/>), else
    /// the item itself (a sprite) or the block it is.</summary>
    public ushort RenderId => ItemRegistry.TryGet(ItemId) is { ThrowBlockId: not 0 } item ? item.ThrowBlockId : ItemId;

    /// <summary>How deep a stuck item's tip sits in what it hit, in blocks.</summary>
    public const float StuckDepth = 0.2f;

    /// <summary>How far the tip of <paramref name="renderId"/> reaches from its center as a thrown (or stuck) projectile:
    /// a 3D item's own tip, a sprite's corner on its diagonal.</summary>
    public static float TipReach(ushort renderId) =>
        (ItemRegistry.TryGet(renderId)?.HeldModel?.Tip.Y ?? 0.70710678f) * ScaleOf(renderId);

    /// <summary>
    /// Where the center of a stuck <paramref name="itemId"/> rests for a flight that stopped at <paramref name="impact"/>
    /// (the projectile's last position, a <see cref="HalfExtent"/> short of what it hit) heading along the unit
    /// <paramref name="heading"/>: back along the shaft, so the tip ends <see cref="StuckDepth"/> inside.
    /// <see cref="StuckImpact"/> is its inverse.
    /// </summary>
    public static Vector3 StuckCenter(ushort itemId, Vector3 impact, Vector3 heading) =>
        impact - heading * StuckBack(itemId);

    /// <summary>The impact point a stuck item's <paramref name="center"/> was placed from (<see cref="StuckCenter"/>).</summary>
    public static Vector3 StuckImpact(ushort itemId, Vector3 center, Vector3 heading) =>
        center + heading * StuckBack(itemId);

    private static float StuckBack(ushort itemId) => MathF.Max(0f, TipReach(itemId) - StuckDepth - HalfExtent);

    /// <summary>Whether the flight ended against terrain (rather than on a mob, or by running out of life in the air).</summary>
    public bool Landed { get; private set; }

    /// <summary>The unit direction it is flying (or was, when it stopped); +X for one with no speed.</summary>
    public Vector3 Heading => _velocity.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(_velocity);

    /// <summary>
    /// The solid cell a throw that stopped at <paramref name="position"/> (a <see cref="HalfExtent"/> short of what it
    /// hit) flying along the unit <paramref name="heading"/> struck: a solid cell its box overlaps once nudged a little
    /// further along one axis it moved along, the axis it moved fastest along first. False when there is none.
    /// </summary>
    public static bool TryStruckCell(Vector3 position, Vector3 heading, ChunkManager chunks, out Vector3 cell)
    {
        Span<int> axes = [0, 1, 2];
        axes.Sort((a, b) => MathF.Abs(heading[b]).CompareTo(MathF.Abs(heading[a])));
        foreach (var axis in axes)
        {
            if (MathF.Abs(heading[axis]) < 1e-4f) continue;
            var probe = BoxSweep.OffsetAxis(position, axis, MathF.Sign(heading[axis]) * StruckNudge);
            if (TrySolidUnder(probe, chunks, out cell)) return true;
        }

        cell = default;
        return false;
    }

    // How far past where it stopped a throw's box is pushed to find what it touched
    private const float StruckNudge = 0.05f;

    /// <summary>The first solid cell the box of a projectile centered at <paramref name="center"/> overlaps, if any.</summary>
    internal static bool TrySolidUnder(Vector3 center, ChunkManager chunks, out Vector3 cell)
    {
        var min = center - new Vector3(HalfExtent);
        var max = center + new Vector3(HalfExtent);
        for (var x = MathUtils.FloorToInt(min.X); x <= MathUtils.FloorToInt(max.X); x++)
        for (var y = MathUtils.FloorToInt(min.Y); y <= MathUtils.FloorToInt(max.Y); y++)
        for (var z = MathUtils.FloorToInt(min.Z); z <= MathUtils.FloorToInt(max.Z); z++)
        {
            if (!BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z))) continue;
            cell = new Vector3(x, y, z);
            return true;
        }

        cell = default;
        return false;
    }

    public float Spin => _flown * 9f;
    /// <summary>The drawn size: a 3D item (<see cref="Item.HeldModel"/>) keeps the size it had in the hand, so it
    /// neither shrinks nor grows as it leaves it; a sprite or a block cube flies at its drop's size, unless its item
    /// names its own (<see cref="Item.ThrowSize"/>, a falling boulder).</summary>
    public float Scale => ItemRegistry.TryGet(ItemId)?.ThrowSize ?? ScaleOf(RenderId);

    /// <summary>The size <paramref name="renderId"/> is drawn at as a thrown (or stuck) projectile; see <see cref="Scale"/>.</summary>
    public static float ScaleOf(ushort renderId) => ItemRegistry.TryGet(renderId) switch
    {
        { HeldModel: not null } item => HeldItemPose.HeldItemScale * item.DisplayScale,
        null => ItemDrop.Size,
        _ => ItemDrop.Size * 1.5f,
    };
    public bool IsExpired => _age >= _lifeSeconds;

    /// <summary>A projectile that falls under <paramref name="gravityScale"/> of <see cref="Gravity"/> (bone shrapnel
    /// spreads sideways) and is spent after <paramref name="lifeSeconds"/>, a throw's by default.</summary>
    public ThrownProjectile(ushort itemId, Vector3 position, Vector3 velocity, float baseDamage, float charge01,
        float gravityScale = 1f, float lifeSeconds = PlayerConfig.ThrowLifetimeSeconds)
    {
        ItemId = itemId;
        Position = position;
        Origin = position;
        _velocity = velocity;
        BaseDamage = baseDamage;
        Charge01 = MathUtils.Clamp01(charge01);
        _gravityScale = MathF.Max(0f, gravityScale);
        _lifeSeconds = lifeSeconds;
        _tumblePhase = Vector3.Dot(position + velocity, new Vector3(12.9898f, 78.233f, 37.719f)) % MathF.Tau;
    }

    /// <summary>A client's mirror of a server projectile takes the newest snapshot's position and velocity and flies on
    /// from there until the next one; its flight clock restarts, since only the server's ends it. A load a mob hauls
    /// (a galeraptor's boulder) is held to its carrier the same way.</summary>
    /// <summary>Adds <paramref name="impulse"/> to a projectile still in flight (a gust blows an arrow off its
    /// line); one that has landed stays.</summary>
    internal void Push(Vector3 impulse)
    {
        if (!Landed) _velocity += impulse;
    }

    internal void MirrorSetState(Vector3 position, Vector3 velocity)
    {
        Position = position;
        _velocity = velocity;
        _age = 0f;
        Landed = false;
    }

    /// <summary>Sends it on with <paramref name="velocity"/> from where it is (a mirror pane returning it, a time bubble
    /// slowing it, a singularity drawing it in); its flight clock runs on. Authoritative only: a client's copy takes the
    /// new course with the next snapshot.</summary>
    internal void Redirect(Vector3 velocity) => _velocity = velocity;

    /// <summary>Ends its flight now (a returned missile that struck its own shooter).</summary>
    internal void Spend() => _age = _lifeSeconds;

    public static float ChargeFactor(float charge01) =>
        MathUtils.Lerp(PlayerConfig.ThrowMinCharge, 1f, MathUtils.Clamp01(charge01));

    public static int DamageFor(float baseDamage, float charge01) =>
        (int)MathF.Round(baseDamage * ChargeFactor(charge01), MidpointRounding.AwayFromZero);

    public int Damage => DamageFor(BaseDamage, Charge01);

    public static Vector3 LaunchVelocity(Vector3 direction, float charge01, float speedScale = 1f)
    {
        if (direction.LengthSquared() < 1e-8f) direction = Vector3.UnitX;
        direction = Vector3.Normalize(direction);
        return direction * (PlayerConfig.ThrowSpeed * speedScale * ChargeFactor(charge01));
    }

    public bool Update(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob>? mobs, out Mob? hit,
        Mob? ignore = null)
    {
        hit = null;
        _age += Math.Max(0f, deltaTime);
        _flown += Math.Max(0f, deltaTime);
        if (IsExpired) return false;

        _velocity.Y = BodyMotion.Fall(_velocity.Y, deltaTime * _gravityScale);
        var movement = _velocity * deltaTime;
        var half = new Vector3(HalfExtent);
        var next = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, chunks, out var hitX);
        next = BoxSweep.MoveOnAxis(next, movement.Z, 2, half, chunks, out var hitZ);
        next = BoxSweep.MoveOnAxis(next, movement.Y, 1, half, chunks, out var hitY);
        Position = next;
        if (hitX || hitY || hitZ)
        {
            Landed = true;
            return false;
        }

        hit = FindMobHit(Position, HalfExtent, mobs, ignore);
        return hit == null;
    }

    /// <summary>
    /// The first living mob (other than <paramref name="ignore"/>) a box of <paramref name="halfExtent"/>
    /// centered at <paramref name="position"/> touches, or null. The test is a box overlap against the
    /// mob's own body, so a tall mob is hittable through its head and shins rather than only near its center.
    /// Shared by thrown items and spell bolts.
    /// </summary>
    public static Mob? FindMobHit(Vector3 position, float halfExtent, IReadOnlyList<Mob>? mobs, Mob? ignore = null)
    {
        if (mobs == null) return null;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob.IsAmbient || mob == ignore) continue;
            if (mob.OverlapsBox(position, halfExtent))
                return mob;
        }
        return null;
    }
}
