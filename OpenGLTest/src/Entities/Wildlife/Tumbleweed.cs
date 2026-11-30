using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The tumbleweed of the steppe and the desert: no animal, a dry ball the wind rolls (<see cref="FeelWind"/>,
/// <see cref="RiggedMob.Tumble"/>: it bounces off what it meets and hops a step), at
/// <see cref="WildlifeConfig.TumbleweedRollSpeed"/>. In a storm it comes at
/// <see cref="WildlifeConfig.TumbleweedStormSpeed"/> and is a blow (<see cref="IsRamming"/>): the first player or mob
/// it touches takes <see cref="WildlifeConfig.TumbleweedDamageMin"/>..<c>Max</c>, and the weed breaks on it. Broken
/// (by that, or by anybody's hand) it drops its sticks. It lives by the critters' rules (<see cref="Critter"/>: one
/// hit point). Main thread only.
/// </summary>
public sealed class Tumbleweed(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.TumbleweedRollSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/tumbleweed.json</c>).</summary>
    public const string EntityName = "tumbleweed";

    private Vector2 _wind;
    private bool _stormy;
    private bool _spent;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Tumbleweed;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.TumbleweedSize;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.TumbleweedSize * 0.5f;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.TumbleweedRollSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.TumbleweedHopSpeed;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.TumbleweedShoveSpeed;

    // Dry twigs do not squish
    /// <inheritdoc />
    public override string? HitSoundGroup => null;

    /// <inheritdoc />
    public override string? DeathSoundGroup => null;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "Tumbleweed");

    /// <inheritdoc />
    public override void FeelWind(Vector2 direction, bool stormy)
    {
        _wind = direction;
        _stormy = stormy;
    }

    /// <summary>Whether a storm drives it hard enough to hurt: stormy, rolling at
    /// <see cref="WildlifeConfig.TumbleweedRamMinSpeed"/> or faster, and not yet broken on anybody.</summary>
    public override bool IsRamming =>
        _stormy && !_spent && !IsDying
        && new Vector2(Velocity.X, Velocity.Z).LengthSquared()
        >= WildlifeConfig.TumbleweedRamMinSpeed * WildlifeConfig.TumbleweedRamMinSpeed;

    // The first body it touches is the only one: it breaks on it (Locomote)
    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim)
    {
        if (!IsRamming) return false;
        _spent = true;
        return true;
    }

    /// <inheritdoc />
    public override int StrikeDamage =>
        Random.Shared.Next(WildlifeConfig.TumbleweedDamageMin, WildlifeConfig.TumbleweedDamageMax + 1);

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => WildlifeConfig.TumbleweedKnockbackSpeed;

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (_spent && !IsDying) TakeDamage(Health);
        var drive = IsDying ? Vector3.Zero : new Vector3(_wind.X, 0f, _wind.Y);
        var speed = (_stormy ? WildlifeConfig.TumbleweedStormSpeed : WildlifeConfig.TumbleweedRollSpeed) * MoveFactor;
        Tumble(drive, speed, WildlifeConfig.TumbleweedRestitution, JumpSpeed, deltaTime, chunks);
    }
}
