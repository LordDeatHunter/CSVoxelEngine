using System;
using System.Numerics;

namespace VoxelEngine.DevStudio;

/// <summary>
/// DevStudio's camera, GL-free: the orbit every section's scene is seen from (yaw, pitch, distance, pan and the TREES
/// section's own zoom), the first-person look of the ITEMS section, and where the previewed model was dragged to.
/// </summary>
internal sealed class StudioCamera
{
    internal const float FieldOfViewY = 70f * MathF.PI / 180f;
    internal const float NearPlane = 0.05f;
    internal const float FarPlane = 200f;
    private const float MaxPitch = 85f;
    private const float MinDistance = 1.2f;
    private const float MaxDistance = 20f;

    private float _yaw = 30f;
    private float _pitch = 12f;
    private Vector3 _pan;

    /// <summary>Blocks from the orbited point.</summary>
    internal float Distance { get; private set; } = 4.5f;

    /// <summary>What the wheel makes of the distance the TREES section fits by itself.</summary>
    internal float TreeZoom { get; private set; } = 1f;

    /// <summary>How far the previewed model was dragged from the origin.</summary>
    internal Vector3 ModelOffset { get; private set; }

    /// <summary>Whether the ITEMS section looks out of the player's eyes.</summary>
    internal bool FirstPerson { get; set; }

    internal float LookYaw { get; set; } = DevStudioProgram.BodyYaw;

    internal float LookPitch { get; set; }

    internal static Matrix4x4 Projection(float aspect, float far = FarPlane) =>
        Matrix4x4.CreatePerspectiveFieldOfView(FieldOfViewY, aspect, NearPlane, far);

    /// <summary>The view orbiting <paramref name="target"/> (panned) from <paramref name="distance"/> blocks.</summary>
    internal Matrix4x4 Orbiting(Vector3 target, float distance, out Vector3 eye)
    {
        target += _pan;
        eye = target + OrbitDirection() * distance;
        return Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY);
    }

    /// <summary>The view out of <paramref name="eye"/> along the look angles.</summary>
    internal Matrix4x4 Looking(Vector3 eye) =>
        Matrix4x4.CreateLookAt(eye, eye + ForwardFrom(LookYaw, LookPitch), Vector3.UnitY);

    /// <summary>Pins the orbit, in degrees and blocks.</summary>
    internal void SetOrbit(float yaw, float pitch, float distance)
    {
        _yaw = yaw;
        _pitch = Math.Clamp(pitch, -MaxPitch, MaxPitch);
        Distance = Math.Clamp(distance, MinDistance, MaxDistance);
    }

    /// <summary>Switches between first and third person, looking straight ahead again.</summary>
    internal void ToggleFirstPerson()
    {
        FirstPerson = !FirstPerson;
        LookYaw = DevStudioProgram.BodyYaw;
        LookPitch = 0f;
    }

    internal void Orbit(Vector2 drag) => SetOrbit(_yaw - drag.X * 0.4f, _pitch + drag.Y * 0.4f, Distance);

    internal void Look(Vector2 drag)
    {
        const float sensitivity = 0.2f;
        LookYaw += drag.X * sensitivity;
        LookPitch = Math.Clamp(LookPitch - drag.Y * sensitivity, -89f, 89f);
    }

    internal void Zoom(float wheel) => SetOrbit(_yaw, _pitch, Distance - wheel * 0.4f);

    internal void ZoomTree(float wheel) => TreeZoom = Math.Clamp(TreeZoom * (wheel > 0 ? 0.9f : 1.1f), 0.3f, 3f);

    /// <summary>Moves the camera along the drag, seen from <paramref name="distance"/> blocks.</summary>
    internal void Pan(Vector2 drag, float distance)
    {
        var (right, up, scale) = ScreenBasis(distance);
        _pan += right * (-drag.X * scale) + up * (drag.Y * scale);
    }

    /// <summary>Moves the model along the drag. Opposite world signs to <see cref="Pan"/>: moving the camera moves the
    /// scene the other way, so the model must translate itself to follow the cursor by the same amount.</summary>
    internal void MoveModel(Vector2 drag, float distance)
    {
        var (right, up, scale) = ScreenBasis(distance);
        ModelOffset += right * (drag.X * scale) - up * (drag.Y * scale);
    }

    // Camera-plane axes plus a distance-scaled pixel step, shared by pan and model move.
    private (Vector3 Right, Vector3 Up, float Scale) ScreenBasis(float distance)
    {
        var forward = -OrbitDirection();
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        return (right, Vector3.Cross(right, forward), distance * 0.0016f);
    }

    private Vector3 OrbitDirection()
    {
        var yaw = _yaw * MathF.PI / 180f;
        var pitch = _pitch * MathF.PI / 180f;
        return new Vector3(
            MathF.Cos(pitch) * MathF.Sin(yaw),
            MathF.Sin(pitch),
            MathF.Cos(pitch) * MathF.Cos(yaw));
    }

    // Camera.GetForwardVector's convention: yaw 0 faces +X, pitch positive looks up.
    private static Vector3 ForwardFrom(float yawDeg, float pitchDeg)
    {
        var yaw = yawDeg * MathF.PI / 180f;
        var pitch = pitchDeg * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(
            MathF.Cos(pitch) * MathF.Cos(yaw),
            MathF.Sin(pitch),
            MathF.Cos(pitch) * MathF.Sin(yaw)));
    }
}
