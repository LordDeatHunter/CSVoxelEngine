using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The grappling hook's hold on the body's motion, for <see cref="PlayerPhysics"/>: the frame's input to the hook (a fresh
/// jump while it holds lets go, keeping the whole swing and adding a small hop), the swing that takes the frame of a body
/// the hook hangs or reels, the tether for frames other rules moved, and the coast after letting go in the air.
/// Velocities are the body's whole velocity in blocks/s, read and written.
/// </summary>
internal sealed class GrappleMotion
{
    /// <summary>Whether the body flies on from a rope it let go of in the air (<see cref="GrappleSwing.Coast"/>), until
    /// the walk ends it (<see cref="Land"/>).</summary>
    public bool Coasting { get; private set; }

    /// <summary>
    /// The hook's frame of input (<see cref="GrappleHook"/>): [R] throws, holds, reels and lets go, crouch + [R] lets rope
    /// out; flight lets go of it. Returns whether <paramref name="jumpPressed"/>, a fresh jump, let go of a holding hook:
    /// it is then spent, no ground or air jump. <paramref name="mobs"/> are the living ones a striking hook may meet.
    /// </summary>
    public bool Update(Camera camera, float deltaTime, IKeyboard keyboard, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs, bool jumpPressed, ref Vector3 velocity)
    {
        var hook = camera.Grapple;
        var held = hook.IsAttached;
        hook.Update(deltaTime, keyboard.IsKeyPressed(Key.R), keyboard.IsKeyPressed(Key.ControlLeft), camera.Position,
            camera.ViewDirection, camera.IsFlying ? null : camera.GearGrapple, chunks, mobs);
        Coasting |= held && !hook.IsAttached && !camera.IsGrounded;
        if (!hook.IsAttached || !jumpPressed) return false;
        Coasting = !camera.IsGrounded;
        hook.LetGo();
        velocity.Y += GrappleConfig.ReleaseHopSpeed;
        camera.SetGrounded(false);
        return true;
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
