using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// The local player's ride, in place of <see cref="PlayerPhysics"/> while seated (<see cref="Camera.Update"/>). In the
/// front seat the keys steer the mount (<see cref="MountMotion"/>), the eye sits on its seat and the mount takes the
/// motion (<see cref="Animal.Carry"/>): W/S/A/D steer along the look, Left Shift sprints a walker, Space jumps a walker
/// or lifts a flyer, Left Shift brings a flyer down, all paid from the mount's stamina. A rider behind
/// (<see cref="Steers"/> false) only sits: the eye follows its seat on the mount wherever the front rider (or nobody)
/// takes it, and the look stays free. In either seat a press of Left Ctrl (sneak) asks to get off
/// (<see cref="WantsOff"/>, which <see cref="Rides"/> answers). Main thread only.
/// </summary>
internal sealed class RideSession
{
    private readonly MountMotion _motion;
    // The sneak held when the ride began (the crouch that clicked) is no request to get off until it is let go
    private bool _sneakWasDown = true;
    private float _ramIn;

    public RideSession(Animal mount, MountSpec spec, int seat = 0)
    {
        Mount = mount;
        Spec = spec;
        Seat = seat;
        _motion = new MountMotion(spec, mount.BodyHalfExtent, mount.BodyHeight, mount.Feet, mount.Facing);
        LastEye = MountMotion.SeatEye(spec, seat, mount.Feet, mount.Facing);
    }

    /// <summary>The animal ridden.</summary>
    public Animal Mount { get; }

    /// <summary>How it carries its riders.</summary>
    public MountSpec Spec { get; }

    /// <summary>The seat the player sits in: 0 is the front.</summary>
    public int Seat { get; }

    /// <summary>Whether the player sits in front and steers.</summary>
    public bool Steers => Seat == 0;

    /// <summary>Whether the rider pressed sneak to get off since the last frame <see cref="Rides"/> looked.</summary>
    public bool WantsOff { get; set; }

    /// <summary>The eye this session put the camera at last; a camera found elsewhere was moved by something else
    /// (a teleport, a respawn), which ends the ride.</summary>
    public Vector3 LastEye { get; private set; }

    /// <summary>How far the seat swayed off its rest place with the mount's body this frame (<see cref="MountSway"/>):
    /// the look only, never the ride.</summary>
    public Vector3 Sway { get; private set; }

    /// <summary>How the seat is turned from its rest with the mount's body this frame; the look only.</summary>
    public Quaternion Tilt { get; private set; } = Quaternion.Identity;

    /// <summary>The mount's motion state (its feet, facing and footing) while the player steers.</summary>
    public MountMotion Motion => _motion;

    /// <summary>One frame: the keys, the step, the eye on the seat and the mount under it.</summary>
    public void Update(Camera camera, float deltaTime, IKeyboard? keyboard, ChunkManager chunks)
    {
        camera.Dodge.Update(deltaTime);
        _ramIn = MathF.Max(0f, _ramIn - deltaTime);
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
            var shift = keyboard.IsKeyPressed(Key.ShiftLeft);
            // A walker's sprint follows the sprint setting (hold or toggle) like the player's own
            if (!Spec.Flies) camera.UpdateSprintLatch(shift);
            input = input with
            {
                Forward = (keyboard.IsKeyPressed(Key.W) ? 1f : 0f) - (keyboard.IsKeyPressed(Key.S) ? 1f : 0f),
                Strafe = (keyboard.IsKeyPressed(Key.D) ? 1f : 0f) - (keyboard.IsKeyPressed(Key.A) ? 1f : 0f),
                Up = space && Spec.Flies,
                Jump = space,
                Down = Spec.Flies && shift,
                Sprint = !Spec.Flies && camera.SprintHeld,
            };
        }

        if (Steers)
        {
            _motion.Step(input, deltaTime, chunks, Mount.Stamina);
            Place(camera);
        }
        else
            Sit(camera);
        // The view rig as on foot: no bob of the rider's own, the F5 camera pulled back from the seat
        camera.UpdateHeadMotion(deltaTime, 0f, false, false, sprintHeld: false, strafe: 0f);
        Sway = MountSway.SeatOffset(Mount, Spec, Seat, out var tilt);
        Tilt = tilt;
        camera.LiftView(Sway.Y);
        camera.UpdateShoulderOffset(chunks, deltaTime);
        camera.RefreshEyeWaterState(chunks);
    }

    /// <summary>
    /// Has the mount ram, for the front rider: it rushes ahead at its top speed (<see cref="MountMotion.Rush"/>) when it
    /// stands on the ground with the breath for it and its last ram is <see cref="TamingConfig.RamCooldownSeconds"/> ago.
    /// Whether it does; the blows are the authoritative side's (<see cref="Animal.TryRam"/>).
    /// </summary>
    public bool Ram()
    {
        if (!Steers || !Mount.CanRam || _ramIn > 0f || Mount.Stamina?.CanSprint == false || !_motion.Rush(TamingConfig.RamSeconds))
            return false;
        _ramIn = TamingConfig.RamCooldownSeconds;
        return true;
    }

    /// <summary>Puts the rider where a server's correction says its eye is: the mount under it, at rest (a rider behind
    /// stays on its seat, wherever the mount is).</summary>
    public void Correct(Camera camera, Vector3 eye)
    {
        if (!Steers)
        {
            Sit(camera);
            return;
        }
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

    // A rider behind sits on its seat of the mount as this side shows it
    private void Sit(Camera camera)
    {
        LastEye = MountMotion.SeatEye(Spec, Seat, Mount.Feet, Mount.Facing);
        camera.SetPosition(LastEye);
        camera.SetGrounded(true);
    }
}
