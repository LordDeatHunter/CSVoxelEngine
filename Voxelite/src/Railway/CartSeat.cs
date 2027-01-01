using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// The local player's seat in a cart (<see cref="Camera.Seat"/>), in place of its own physics while it rides: the eye
/// sits on the cart's seat as the cart is drawn (blended between steps, so it never judders), and the keys become the
/// cart's input: W pushes along the way the player looks, S brakes, A and D pick the way at the next switch, Ctrl gets
/// off. <see cref="CartRiding"/> starts and ends it.
/// </summary>
internal sealed class CartSeat(Cart cart)
{
    private bool _sneakWasDown = true;

    /// <summary>The cart the player sits in.</summary>
    public Cart Cart { get; } = cart;

    /// <summary>The keys as cart input this frame.</summary>
    public CartInput Input { get; private set; }

    /// <summary>Whether the player pressed to get off.</summary>
    public bool WantsOff { get; set; }

    /// <summary>Where the eye was put last.</summary>
    public Vector3 LastEye { get; private set; }

    /// <summary>The body yaw the seat faces, in degrees, for the sitting pose (<see cref="BodyYawOf"/>).</summary>
    public float Yaw { get; private set; }

    /// <summary>How far past the last cart step the frame is (set by the world each frame before the camera's update).</summary>
    public float Blend { get; set; }

    /// <summary>One frame: the keys, then the eye on the seat.</summary>
    public void Update(Camera camera, float deltaTime, IKeyboard? keyboard, ChunkManager chunks)
    {
        camera.Dodge.Update(deltaTime);
        if (keyboard != null)
        {
            camera.UpdateShoulderToggle(keyboard);
            camera.SetShoulderBlendT(Math.Clamp(camera.ShoulderBlendT
                + (camera.IsShoulderSurf ? deltaTime : -deltaTime) / Camera.ShoulderTransitionSeconds, 0f, 1f));
            var sneak = keyboard.IsKeyPressed(Key.ControlLeft);
            if (sneak && !_sneakWasDown) WantsOff = true;
            _sneakWasDown = sneak;
            var forward = keyboard.IsKeyPressed(Key.W);
            var back = keyboard.IsKeyPressed(Key.S);
            var right = keyboard.IsKeyPressed(Key.D);
            var left = keyboard.IsKeyPressed(Key.A);
            Input = new CartInput((sbyte)((forward ? 1 : 0) - (back ? 1 : 0)), (sbyte)((right ? 1 : 0) - (left ? 1 : 0)));
        }
        Place(camera);
        camera.UpdateHeadMotion(deltaTime, 0f, false, false, sprintHeld: false, strafe: 0f);
        camera.UpdateShoulderOffset(chunks, deltaTime);
        camera.RefreshEyeWaterState(chunks);
    }

    /// <summary>A cart's forward as the body yaw of a rider facing along it, in degrees (the player model faces its
    /// yaw's opposite way, like a mount's <see cref="Player.Posing.RidePose.YawOf"/>).</summary>
    public static float BodyYawOf(Vector3 forward) => RidePose.YawOf(MathF.Atan2(-forward.X, -forward.Z));

    /// <summary>Puts the eye on the seat as the cart is drawn now.</summary>
    public void Place(Camera camera)
    {
        var pose = Cart.PoseAt(Blend);
        LastEye = pose.Position + new Vector3(0f, RailConfig.SeatEyeHeight, 0f);
        Yaw = BodyYawOf(pose.Forward);
        camera.SetPosition(LastEye);
        camera.SetGrounded(true);
    }
}
