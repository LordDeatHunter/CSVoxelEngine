using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife.Perching;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The water strider of the ponds and rivers: it stands on the water and skates over it in jerks, one stroke of
/// <see cref="WildlifeConfig.StriderStrokeSeconds"/> toward where it is going, then a glide of
/// <see cref="WildlifeConfig.StriderGlideMinSeconds"/>..<c>Max</c>. It never leaves the water: a stroke that would
/// carry it over anything else is not made. A critter of one hit point (<see cref="Critter"/>). Main thread only.
/// </summary>
public sealed class WaterStrider(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.StriderStrokeSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/water_strider.json</c>).</summary>
    public const string EntityName = "water_strider";

    private Vector3 _stroke;
    private float _strokeLeft;
    private float _glideLeft;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.WaterStrider;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.StriderHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.StriderHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.StriderStrokeSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    /// <remarks>It stands on the water.</remarks>
    protected override float RestingDepth => 0f;

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle and walk clips.</summary>
    public static void ValidateContent(EntityType type) => ValidateWalker(type, "WaterStrider");

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        _strokeLeft -= deltaTime;
        _glideLeft -= deltaTime;
        if (_strokeLeft <= 0f && _glideLeft <= 0f && move != Vector3.Zero && !IsDying)
        {
            var flat = new Vector3(move.X, 0f, move.Z);
            _stroke = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
            _strokeLeft = WildlifeConfig.StriderStrokeSeconds;
            _glideLeft = _strokeLeft + Roll(WildlifeConfig.StriderGlideMinSeconds, WildlifeConfig.StriderGlideMaxSeconds);
        }

        var push = _strokeLeft > 0f && WaterAhead(chunks, Position, _stroke, BodyHalfHeight) ? _stroke : Vector3.Zero;
        base.Locomote(push, target, wander, deltaTime, chunks);
    }

    /// <summary>Whether water lies under the point <see cref="WildlifeConfig.StriderProbeBlocks"/> ahead of a body at
    /// <paramref name="position"/> (its center, <paramref name="halfHeight"/> over its feet) along
    /// <paramref name="direction"/>: where a stroke may carry a strider.</summary>
    public static bool WaterAhead(ChunkManager chunks, Vector3 position, Vector3 direction, float halfHeight)
    {
        var ahead = position + direction * WildlifeConfig.StriderProbeBlocks;
        var (x, y, z) = new Vector3(ahead.X, position.Y - halfHeight - 0.2f, ahead.Z).BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out _) && PerchSearch.IsCalmWater(id);
    }
}
