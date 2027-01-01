using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One detached rig part. Advance only to the mob's current death tick so shadows,
/// reflections and the main pass share one trajectory even when a frame skips a pass.</summary>
internal sealed class BoneFall
{
    private readonly Matrix4x4 _local;
    private readonly Vector3 _half;
    private readonly float _pitch;
    private readonly float _yaw;
    private Matrix4x4 _rotation = Matrix4x4.Identity;
    private Vector3 _center;
    private Vector3 _velocity;
    private int _tick;
    private bool _spinning = true;

    internal BoneFall(Matrix4x4 pose, Vector3 min, Vector3 max, int part)
    {
        _center = Vector3.Transform((min + max) * 0.5f, pose);
        _local = pose * Matrix4x4.CreateTranslation(-_center);
        _half = (max - min) * 0.5f;
        // Golden-angle spacing separates neighboring parts without consuming gameplay RNG.
        var angle = part * 2.399963f;
        var heading = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        _velocity = heading * (JuiceConfig.BoneSpeed * (1f + heading.X * 0.25f));
        _velocity.Y = JuiceConfig.BoneLift * (0.65f + 0.35f * heading.Z);
        _pitch = (part % 2 == 0 ? 1f : -1f) * MathF.PI * 0.5f;
        _yaw = 1f + heading.Z * 2f;
    }

    internal Matrix4x4 Pose(ChunkManager chunks, float progress, float duration)
    {
        var target = (int)(progress * duration / JuiceConfig.BoneStep);
        while (_tick < target)
        {
            _tick++;
            Step(chunks, _tick * JuiceConfig.BoneStep, duration);
        }

        return _local * _rotation * Matrix4x4.CreateScale(Size(progress)) * Matrix4x4.CreateTranslation(_center);
    }

    private static float Size(float progress) => 1f - MathUtils.SmoothStep(0.76f, 1f, progress);

    private void Step(ChunkManager chunks, float time, float duration)
    {
        const float dt = JuiceConfig.BoneStep;
        var size = Size(time / duration);
        if (_tick == 1) ClearInitialOverlap(chunks);
        if (_spinning)
        {
            var spin = MathF.Min(1f, time / JuiceConfig.BoneTurnSeconds);
            var turn = Matrix4x4.CreateRotationX(_pitch * spin) * Matrix4x4.CreateRotationY(_yaw * spin);
            // A sweep catches translation only. Reject a turn that would swing a tip into a wall.
            if (!BoxSweep.IsColliding(_center, Extents(turn) * size, chunks))
                _rotation = turn;
            _spinning = spin < 1f;
        }

        _velocity.Y = BodyMotion.Fall(_velocity.Y, dt);
        _center = BoxSweep.MoveBody(_center, _velocity * dt, Extents(_rotation) * size, chunks,
            out var hitX, out var hitZ, out var hitY);
        if (!hitX && !hitZ && !hitY) return;

        if (hitY && _velocity.Y < 0f)
        {
            _spinning = false;
            BodyMotion.DampOnGround(ref _velocity, dt);
        }
        _velocity = BodyMotion.Rebound(_velocity, hitX, hitY, hitZ, JuiceConfig.BoneRestitution, JuiceConfig.BoneMinImpact);
    }

    // A posed weapon or elbow can already extend past the live mob's collision box.
    // Find the nearest open axis before sweeping, otherwise every small move is blocked.
    private void ClearInitialOverlap(ChunkManager chunks)
    {
        var half = Extents(_rotation);
        if (!BoxSweep.IsColliding(_center, half, chunks)) return;
        for (var distance = BoxSweep.StepSize; distance <= 1f; distance += BoxSweep.StepSize)
        for (var axis = 0; axis < 3; axis++)
        for (var sign = 1; sign >= -1; sign -= 2)
        {
            var candidate = BoxSweep.OffsetAxis(_center, axis, sign * distance);
            if (BoxSweep.IsColliding(candidate, half, chunks)) continue;
            _center = candidate;
            return;
        }
    }

    // Project all three local axes. Held items can be scaled and much thinner than a bone.
    private Vector3 Extents(Matrix4x4 rotation)
    {
        var m = _local * rotation;
        return Vector3.Abs(new Vector3(m.M11, m.M12, m.M13)) * _half.X
             + Vector3.Abs(new Vector3(m.M21, m.M22, m.M23)) * _half.Y
             + Vector3.Abs(new Vector3(m.M31, m.M32, m.M33)) * _half.Z;
    }
}
