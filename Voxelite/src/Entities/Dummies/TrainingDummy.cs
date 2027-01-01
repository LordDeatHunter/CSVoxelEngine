using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Dummies;

/// <summary>
/// The training dummy: straw on a post with a sign on its chest. It is a mob so that every blow, throw and spell finds it
/// like any other, but a <see cref="Mob.IsFixture"/> one: each hit is counted (<see cref="Meter"/>) and shown, and its
/// pool is full again at once, so it never dies. Nothing moves it: a push only sets it rocking on its post
/// (<see cref="Shove"/>), and it falls when the ground under it goes. Its status effects run as on a mob of its pool.
/// Owned by <see cref="Simulation.Dummies.TrainingDummies"/>. Main thread only.
/// </summary>
public sealed class TrainingDummy : RiggedMob
{
    /// <summary>The entity file name (<c>assets/data/entities/training_dummy.json</c>).</summary>
    public const string EntityName = "training_dummy";

    /// <summary>The rig part the sign hangs in, whose front face the number is written on.</summary>
    public const string SignPart = "Sign";

    private readonly List<int> _unshown = [];
    // How far it leans along world X and Z, in radians
    private Spring _swayX = new(DummyConfig.SwayHertz, DummyConfig.SwayDamping);
    private Spring _swayZ = new(DummyConfig.SwayHertz, DummyConfig.SwayDamping);
    private float _fallSpeed;
    private bool _mirrored;

    public TrainingDummy(EntityType type, Vector3 position, float yaw, bool spawnIn = true) : base(type, position, 1f, spawnIn) =>
        Facing = yaw;

    /// <summary>What it was dealt a second, the number on its sign.</summary>
    public DamageMeter Meter { get; } = new();

    /// <summary>Everything it ever took since it was set up (wrapping), which tells a client's mirror of each hit.</summary>
    public int TotalDamage { get; private set; }

    /// <summary>The newest push as the wire carries it: its heading in the low byte, its strength in the high one.</summary>
    public ushort NetSway { get; private set; }

    /// <inheritdoc />
    protected override float BaseBodyHeight => DummyConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => DummyConfig.HalfWidth;

    /// <inheritdoc />
    public override bool ShowsHealthbar => false;

    /// <inheritdoc />
    protected override bool Suffocates => false;

    /// <inheritdoc />
    /// <remarks>Never moving on its own: only its fall.</remarks>
    public override Vector3 Velocity => new(0f, _fallSpeed, 0f);

    /// <inheritdoc />
    protected override void SetVelocity(Vector3 velocity) => _fallSpeed = MathF.Min(0f, velocity.Y);

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        var hits = HitsTaken;
        base.TakeDamage(amount);
        if (HitsTaken == hits) return;
        Health = MaxHealth;
        Meter.Add(LastHitDamage);
        TotalDamage = unchecked(TotalDamage + LastHitDamage);
        _unshown.Add(LastHitDamage);
        // A blow's own push follows and takes over; a status effect's tick has none
        Sway(-FacingDirection, DummyConfig.TickShove);
    }

    /// <summary>Hands over the hits taken since the last call, each to float as a damage number.</summary>
    public void TakeUnshownHits(List<int> into)
    {
        into.AddRange(_unshown);
        _unshown.Clear();
    }

    /// <inheritdoc />
    /// <remarks>It rocks on its post and stays where it is.</remarks>
    public override void Shove(Vector3 direction, float speed)
    {
        direction.Y = 0f;
        if (direction.LengthSquared() < 1e-6f || speed <= 0f) return;
        Sway(Vector3.Normalize(direction), speed);
    }

    private void Sway(Vector3 direction, float speed)
    {
        var turn = MathF.Atan2(direction.Z, direction.X) / MathF.Tau;
        var strength = MathUtils.Clamp01(speed / DummyConfig.NetShoveMax);
        NetSway = (ushort)((byte)(int)MathF.Round(turn * 256f) | (int)MathF.Round(strength * 255f) << 8);

        var rate = new Vector2(_swayX.Velocity, _swayZ.Velocity)
                   + new Vector2(direction.X, direction.Z) * (speed * DummyConfig.SwayPerShove);
        if (rate.Length() > DummyConfig.SwayMaxRate) rate *= DummyConfig.SwayMaxRate / rate.Length();
        _swayX.Velocity = rate.X;
        _swayZ.Velocity = rate.Y;
    }

    /// <inheritdoc />
    internal override void Nudge(Vector3 delta, ChunkManager chunks) { }

    /// <summary>One authoritative frame: its clocks, its status effects and its fall. One whose ground is not loaded waits
    /// where it stands.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        TickBody(deltaTime);
        Meter.Tick(deltaTime);
        UpdateHazards(deltaTime, chunks);
        Fall(deltaTime, chunks);
        Animate(deltaTime);
    }

    private void Fall(float deltaTime, ChunkManager chunks)
    {
        var below = (Feet - new Vector3(0f, 0.5f, 0f)).BlockCell();
        if (!chunks.TryGetCell(below.X, below.Y, below.Z, out _, out _))
        {
            _fallSpeed = 0f;
            return;
        }
        _fallSpeed = BodyMotion.Fall(_fallSpeed, deltaTime);
        Position = BoxSweep.MoveOnAxis(Position, _fallSpeed * deltaTime, 1, HalfExtents, chunks, out var landed);
        IsGrounded = landed;
        if (landed) _fallSpeed = 0f;
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        StepSway(deltaTime);
    }

    private void Animate(float deltaTime)
    {
        Animation.Update(deltaTime, 0f);
        StepSway(deltaTime);
    }

    private void StepSway(float deltaTime)
    {
        _swayX.Step(0f, deltaTime);
        _swayZ.Step(0f, deltaTime);
    }

    /// <summary>A client's mirror takes what the server sent: the number on the sign, and, when the damage taken moved, a
    /// hit of the difference with the push it came with. The first snapshot only sets the count.</summary>
    public void MirrorNet(float dps, int totalDamage, ushort sway)
    {
        Meter.Hold(dps);
        var dealt = unchecked(totalDamage - TotalDamage);
        TotalDamage = totalDamage;
        var seen = _mirrored;
        _mirrored = true;
        if (!seen || dealt <= 0) return;
        _unshown.Add(dealt);
        _hitFlash = 1f;
        Animation.PlayOverlay(HurtClip);
        var turn = (sway & 0xFF) / 256f * MathF.Tau;
        Sway(new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)), (sway >> 8) / 255f * DummyConfig.NetShoveMax);
    }

    /// <inheritdoc />
    /// <remarks>Its whole body leans from the foot of the post the way it was pushed, and springs back.</remarks>
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        var effect = Matrix4x4.CreateTranslation(-feet)
                     * Matrix4x4.CreateScale(MathF.Max(MathUtils.EaseOutBack(SpawnProgress), 0.001f));
        var lean = new Vector2(_swayX.Value, _swayZ.Value);
        var angle = lean.Length();
        if (angle > 1e-4f)
        {
            var axis = Vector3.Cross(Vector3.UnitY, new Vector3(lean.X, 0f, lean.Y) / angle);
            effect *= Matrix4x4.CreateFromAxisAngle(axis, MathF.Min(angle, DummyConfig.SwayMaxLean));
        }
        return effect * Matrix4x4.CreateTranslation(feet);
    }
}
