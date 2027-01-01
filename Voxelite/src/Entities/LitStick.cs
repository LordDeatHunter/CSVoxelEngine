using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Entities;

/// <summary>
/// A thrown explosive item burning its fuse (dynamite): it flies end over end, bounces lightly off blocks and bodies,
/// rolls to rest lying flat and goes off when the fuse has run out (<see cref="ExplosionManager"/>, which owns every one).
/// Water puts it out and lava sets it off at once. It is drawn as its item's sprite with the fuse lit
/// (<see cref="Item.Explosive"/>'s <see cref="ExplosiveProfile.LitTexture"/>). A client flies copies of the server's, and
/// of its own throws before the server answers (<see cref="Networking.Client.ExplosiveMirrors"/>).
/// </summary>
public sealed class LitStick
{
    // The box it collides with: about the stick as it lies on the ground
    private static readonly Vector3 Half = new(0.12f, 0.06f, 0.12f);

    // Where the spark sits on the sprite, whose fuse runs to its upper right, in shares of its size from the middle
    private static readonly Vector3 SparkOnSprite = new(0.39f, 0.41f, 0f);

    private Vector3 _velocity;
    // How far the drawn stick still is from where it really is, on a client whose server put it elsewhere
    private Vector3 _shownGap;
    // Its turn about its own flat side, and how far it has lain down: 0 upright in the air, 1 flat on the ground
    private float _turn;
    private float _lain;
    private readonly float _heading;
    // Seconds since it last lay on the ground: one at rest leaves it for a frame now and then
    private float _airborne = float.MaxValue;

    public ushort ItemId { get; }

    /// <summary>What goes off when the fuse has run out.</summary>
    public ExplosiveProfile Charge { get; }

    /// <summary>Seconds left on the fuse.</summary>
    public float FuseRemaining { get; private set; }

    /// <summary>The <c>PlayerContext.PlayerId</c> of the multiplayer player who threw it, or 0: the thrower's client takes
    /// the server's stick for the one it already flies.</summary>
    public int ThrowerId { get; init; }

    /// <summary>The player whose kills its blast's are, or null. Authoritative only.</summary>
    internal PlayerHealth? Owner { get; init; }

    /// <summary>On a connected client, the sequence id of the <c>Throw</c> intent this copy predicted (0 elsewhere).</summary>
    internal int IntentSeq { get; set; }

    /// <summary>Whether the fuse has run out and this should go off.</summary>
    public bool IsDue => FuseRemaining <= 0f && !IsDoused;

    /// <summary>Whether water put it out.</summary>
    public bool IsDoused { get; private set; }

    public Vector3 Position { get; private set; }

    /// <summary>Current velocity in blocks per second.</summary>
    public Vector3 Velocity => _velocity;

    /// <summary>Where the middle of the drawn stick is.</summary>
    public Vector3 ShownPosition => Position + _shownGap - new Vector3(0f, _lain * (Half.Y - 0.02f), 0f);

    /// <summary>The turn of the drawn sprite, before its position: about its flat side as it tumbles and rolls, and laid
    /// down as it comes to rest.</summary>
    public Matrix4x4 Orientation =>
        Matrix4x4.CreateRotationZ(_turn) * Matrix4x4.CreateRotationX(-MathF.PI / 2f * _lain)
                                         * Matrix4x4.CreateRotationY(_heading);

    /// <summary>Where the spark on its fuse is, which lights the ground around it.</summary>
    public Vector3 Spark => ShownPosition + Vector3.Transform(SparkOnSprite * Size, Orientation);

    /// <summary>The edge of the drawn sprite, in blocks: a thrown sprite's.</summary>
    public static float Size => ItemDrop.Size * 1.5f;

    /// <summary>How white it flashes, 0..1: not at all until the end of its fuse, then a strobe that quickens.</summary>
    public float WhiteFlash
    {
        get
        {
            if (FuseRemaining >= ExplosionConfig.StickFlashSeconds) return 0f;
            var left = MathF.Max(0f, FuseRemaining) / ExplosionConfig.StickFlashSeconds;
            // The blinks still to come before the blast: 5 a second at first, 15 at the end
            var blinks = ExplosionConfig.StickFlashSeconds * (15f * left - 5f * left * left);
            return ((int)(blinks * 2f) & 1) == 0 ? 0.75f : 0f;
        }
    }

    public LitStick(ushort itemId, ExplosiveProfile charge, Vector3 position, Vector3 velocity, float fuseSeconds)
    {
        ItemId = itemId;
        Charge = charge;
        Position = position;
        _velocity = velocity;
        FuseRemaining = fuseSeconds;
        // Turned a little off the line it flies along, so whoever threw it and whoever it flies past both see its side
        _heading = velocity.X * velocity.X + velocity.Z * velocity.Z > 1e-6f
            ? MathF.Atan2(velocity.X, velocity.Z) + MathF.PI * 0.8f
            : Random.Shared.NextSingle() * MathF.Tau;
    }

    /// <summary>A client's copy takes a server snapshot; what is drawn glides over to it from where it was.</summary>
    internal void MirrorSetState(Vector3 position, Vector3 velocity, float fuseRemaining)
    {
        _shownGap += Position - position;
        if (_shownGap.LengthSquared() > ExplosionConfig.StickCatchUpMaxBlocks * ExplosionConfig.StickCatchUpMaxBlocks)
            _shownGap = Vector3.Zero;
        Position = position;
        _velocity = velocity;
        FuseRemaining = fuseRemaining;
    }

    /// <summary>Flies a client's copy on between snapshots and burns its fuse down, never to a blast: only the server's
    /// goes off, or out.</summary>
    internal void AnimateMirror(float deltaTime, ChunkManager? chunks, IReadOnlyList<Mob>? bodies)
    {
        FuseRemaining = MathF.Max(0f, FuseRemaining - deltaTime);
        _shownGap *= MathF.Exp(-ExplosionConfig.StickCatchUpRate * deltaTime);
        var (x, y, z) = Position.BlockCell();
        if (chunks?.ChunkAt(x, y, z) != null) Move(deltaTime, chunks, bodies);
    }

    /// <summary>Another blast caught it: shoved by <paramref name="impulse"/> and burning no longer than
    /// <paramref name="fuseSeconds"/> more.</summary>
    internal void Hurry(float fuseSeconds, Vector3 impulse)
    {
        _velocity += impulse;
        FuseRemaining = MathF.Min(FuseRemaining, fuseSeconds);
    }

    /// <summary>Burns the fuse and flies the stick on; in a fluid it goes out, or off when the fluid burns. A body of
    /// <paramref name="bodies"/> stops it, and it drops at its feet. Main thread only.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob>? bodies)
    {
        FuseRemaining -= deltaTime;
        Move(deltaTime, chunks, bodies);

        var (x, y, z) = Position.BlockCell();
        if (Position.Y >= chunks.GetFluidSurfaceGlobal(x, y, z)) return;
        if (BurningFluid.Is(chunks.GetBlockGlobal(x, y, z))) FuseRemaining = 0f;
        else IsDoused = true;
    }

    private void Move(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob>? bodies)
    {
        if (deltaTime <= 0f) return;
        _velocity.Y = BodyMotion.Fall(_velocity.Y, deltaTime);
        var movement = _velocity * deltaTime;
        Position = BoxSweep.MoveOnAxis(Position, movement.X, 0, Half, chunks, out var hitX);
        Position = BoxSweep.MoveOnAxis(Position, movement.Z, 2, Half, chunks, out var hitZ);
        Position = BoxSweep.MoveOnAxis(Position, movement.Y, 1, Half, chunks, out var hitY);
        var landing = hitY && _velocity.Y < 0f;
        _velocity = BodyMotion.Rebound(_velocity, hitX, hitY, hitZ, ExplosionConfig.StickRestitution,
            ExplosionConfig.StickBounceMinSpeed);

        _airborne = landing ? _velocity.Y == 0f ? 0f : float.MaxValue : _airborne + deltaTime;
        var rolling = _airborne < ExplosionConfig.StickGroundSeconds;
        if (rolling) Roll(ExplosionConfig.StickRollDrag * deltaTime);
        // Each bounce off the ground drags on it at once
        else if (landing) Brake(ExplosionConfig.StickGroundGrip);

        // A body it flies into stops it like a soft wall
        var level = new Vector2(_velocity.X, _velocity.Z).Length();
        if (level > ExplosionConfig.StickBounceMinSpeed && ThrownProjectile.FindMobHit(Position, Half.X, bodies) != null)
        {
            Brake(-ExplosionConfig.StickRestitution);
            _velocity.Y = MathF.Min(_velocity.Y, 0f);
        }

        _lain = MathUtils.Damp(_lain, rolling ? 1f : 0f, ExplosionConfig.StickSettleRate, deltaTime);
        _turn += rolling ? level * ExplosionConfig.StickRollTurn * deltaTime : -ExplosionConfig.StickTumbleRate * deltaTime;
    }

    private void Brake(float kept)
    {
        _velocity.X *= kept;
        _velocity.Z *= kept;
    }

    private void Roll(float drag)
    {
        Brake(MathF.Exp(-drag));
        if (_velocity.X * _velocity.X + _velocity.Z * _velocity.Z < 0.05f * 0.05f) Brake(0f);
    }
}
