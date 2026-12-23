using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// The local player's ride, in place of <see cref="PlayerPhysics"/> while seated (<see cref="Camera.Update"/>): the keys
/// steer the mount (<see cref="MountMotion"/>), the eye sits on its seat and the mount takes the motion
/// (<see cref="Animal.Carry"/>). W/S/A/D steer along the look, Space jumps a walker or lifts a flyer, Left Shift brings
/// a flyer down, and a press of Left Ctrl (sneak) asks to get off (<see cref="WantsOff"/>, which <see cref="Rides"/>
/// answers). Main thread only.
/// </summary>
internal sealed class RideSession
{
    private readonly MountMotion _motion;
    // The sneak held when the ride began (the crouch that clicked) is no request to get off until it is let go
    private bool _sneakWasDown = true;

    public RideSession(Animal mount, MountSpec spec)
    {
        Mount = mount;
        Spec = spec;
        _motion = new MountMotion(spec, mount.BodyHalfExtent, mount.BodyHeight, mount.Feet, mount.Facing);
        LastEye = _motion.Eye;
    }

    /// <summary>The animal ridden.</summary>
    public Animal Mount { get; }

    /// <summary>How it carries its rider.</summary>
    public MountSpec Spec { get; }

    /// <summary>Whether the rider pressed sneak to get off since the last frame <see cref="Rides"/> looked.</summary>
    public bool WantsOff { get; set; }

    /// <summary>The eye this session put the camera at last; a camera found elsewhere was moved by something else
    /// (a teleport, a respawn), which ends the ride.</summary>
    public Vector3 LastEye { get; private set; }

    /// <summary>How far the seat swayed off its rest place with the mount's body this frame (<see cref="MountSway"/>):
    /// the look only, never the ride.</summary>
    public Vector3 Sway { get; private set; }

    /// <summary>The mount's motion state (its feet, facing and footing).</summary>
    public MountMotion Motion => _motion;

    /// <summary>One frame: the keys, the step, the eye on the seat and the mount under it.</summary>
    public void Update(Camera camera, float deltaTime, IKeyboard? keyboard, ChunkManager chunks)
    {
        camera.Dodge.Update(deltaTime);
        var input = default(RideInput) with { Look = camera.GetForwardVector() };
        if (keyboard != null)
        {
            camera.UpdateShoulderToggle(keyboard);
            camera.SetShoulderBlendT(Math.Clamp(camera.ShoulderBlendT
                + (camera.IsShoulderSurf ? deltaTime : -deltaTime) / Camera.ShoulderTransitionSeconds, 0f, 1f));
            var sneak = keyboard.IsKeyPressed(Key.ControlLeft);
            if (sneak && !_sneakWasDown) WantsOff = true;
            _sneakWasDown = sneak;
            var space = keyboard.IsKeyPressed(Key.Space);
            input = input with
            {
                Forward = (keyboard.IsKeyPressed(Key.W) ? 1f : 0f) - (keyboard.IsKeyPressed(Key.S) ? 1f : 0f),
                Strafe = (keyboard.IsKeyPressed(Key.D) ? 1f : 0f) - (keyboard.IsKeyPressed(Key.A) ? 1f : 0f),
                Up = space && Spec.Flies,
                Jump = space,
                Down = Spec.Flies && keyboard.IsKeyPressed(Key.ShiftLeft),
            };
        }

        _motion.Step(input, deltaTime, chunks);
        Place(camera);
        // The view rig as on foot: no bob of the rider's own, the F5 camera pulled back from the seat
        camera.UpdateHeadMotion(deltaTime, 0f, false, false, sprintHeld: false, strafe: 0f);
        Sway = MountSway.SeatOffset(Mount, Spec);
        camera.LiftView(Sway.Y);
        camera.UpdateShoulderOffset(chunks, deltaTime);
        camera.RefreshEyeWaterState(chunks);
    }

    /// <summary>Puts the rider where a server's correction says its eye is: the mount under it, at rest.</summary>
    public void Correct(Camera camera, Vector3 eye)
    {
        _motion.Place(eye - new Vector3(0f, MountMotion.EyeOverFeet(Spec), 0f));
        Place(camera);
    }

    private void Place(Camera camera)
    {
        LastEye = _motion.Eye;
        camera.SetPosition(LastEye);
        camera.SetGrounded(true);
        Mount.Carry(_motion.BodyCenter, _motion.Velocity, _motion.Facing, _motion.Grounded);
    }
}
