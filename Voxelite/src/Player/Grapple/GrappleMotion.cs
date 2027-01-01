using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The grappling hook's hold on the body's motion, for <see cref="PlayerPhysics"/>: the frame's input to the hook
/// (releasing [R] lets go, keeping the whole swing), the swing that takes the frame of a body
/// the hook hangs or reels, the tether for frames other rules moved, and the coast after letting go in the air.
/// Velocities are the body's whole velocity in blocks/s, read and written.
/// </summary>
internal sealed class GrappleMotion
{
    /// <summary>Whether the body flies on from a rope it let go of in the air (<see cref="GrappleSwing.Coast"/>), until
    /// the walk ends it (<see cref="Land"/>).</summary>
    public bool Coasting { get; private set; }

    /// <summary>
    /// The hook's frame of input (<see cref="GrappleHook"/>): holding [R] throws and keeps it out, releasing it calls
    /// it back or lets go, and while the hook holds Space reels in and crouch lets rope out; flight lets go of it. A body in the air that lets go while the reel winds
    /// keeps the pull and gets a small hop on top (<see cref="GrappleConfig.ReleaseHopSpeed"/>).
    /// <paramref name="mobs"/> are the living ones a striking hook may meet.
    /// </summary>
    public void Update(Camera camera, float deltaTime, IKeyboard keyboard, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs, ref Vector3 velocity)
    {
        var hook = camera.Grapple;
        var held = hook.IsAttached;
        var winding = hook.PullSpeed > 0f;
        var letGo = hook.Update(deltaTime, keyboard.IsKeyPressed(Key.R), keyboard.IsKeyPressed(Key.Space),
            keyboard.IsKeyPressed(Key.ControlLeft), camera.Position, camera.ViewDirection,
            camera.IsFlying ? null : camera.GearGrapple, chunks, mobs);
        if (camera.IsGrounded) return;
        Coasting |= held && !hook.IsAttached;
        if (letGo && winding) velocity.Y += GrappleConfig.ReleaseHopSpeed;
    }

    /// <summary>Ends the coast: the body landed, swims, flies or is slower than its walk.</summary>
    public void Land() => Coasting = false;

    /// <summary>
    /// The swing's frame (<see cref="GrappleSwing.Step"/>): a body the held hook hangs in the air, or that its reel pulls,
    /// swings on the rope instead of walking and falling, <paramref name="moveInput"/> (WASD) pushing it gently. Water, a
    /// climbing rope, a dodge, flight, a body stuck in a block (left to the walk, which pushes it out) and one standing on
    /// the ground with nothing reeling move by their own rules (then <see cref="Tether"/>). Moves the camera and returns
    /// whether the body stands on something, or null when the swing does not take the frame.
    /// </summary>
    public static bool? Swing(Camera camera, float deltaTime, ChunkManager chunks, Vector3 moveInput, bool inWater,
        bool dodging, ref Vector3 velocity)
    {
        var hook = camera.Grapple;
        if (!hook.IsAttached || inWater || dodging || camera.IsFlying) return null;
        if (camera.IsGrounded && hook.PullSpeed <= 0f || PlayerBodyProbe.OnClimbable(camera.Position, chunks)
            || BodyCollision.BodyCollides(camera.Position, chunks))
            return null;
        var eye = camera.Position;
        var grounded = GrappleSwing.Step(ref eye, ref velocity, hook.Tip, hook.RopeLength, hook.PullSpeed,
            hook.IsReeling, moveInput * GrappleConfig.SwingPushAcceleration, deltaTime, chunks);
        camera.SetPosition(eye);
        return grounded;
    }

    /// <summary>Keeps a body that walked or swam this frame within the holding rope's reach (<see cref="GrappleSwing.Tether"/>).</summary>
    public static void Tether(Camera camera, ChunkManager chunks, ref Vector3 velocity)
    {
        var hook = camera.Grapple;
        if (!hook.IsAttached) return;
        camera.SetPosition(GrappleSwing.Tether(camera.Position, ref velocity, hook.Tip, hook.RopeLength, chunks));
    }
}
