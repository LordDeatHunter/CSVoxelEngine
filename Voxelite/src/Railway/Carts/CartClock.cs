using System;

namespace VoxelEngine.Railway.Carts;

/// <summary>
/// The carts' fixed step: a frame's time goes into an accumulator and comes out as whole steps of
/// <see cref="RailConfig.StepsPerSecond"/> (at most <see cref="RailConfig.MaxStepsPerFrame"/> a frame), so a cart moves
/// the same at 30 and 240 frames a second and on the server and every client; what is left over is how far the drawn
/// pose blends toward the last step (<see cref="Blend"/>). GL-free.
/// </summary>
public sealed class CartClock
{
    /// <summary>One step's length, in seconds.</summary>
    public const float StepSeconds = 1f / RailConfig.StepsPerSecond;

    private float _carry;

    /// <summary>How many steps <paramref name="deltaTime"/> seconds make, carrying the rest to the next frame.</summary>
    public int Advance(float deltaTime)
    {
        if (!(deltaTime > 0f)) return 0;
        _carry += deltaTime;
        var steps = (int)(_carry / StepSeconds);
        _carry -= steps * StepSeconds;
        if (steps <= RailConfig.MaxStepsPerFrame) return steps;
        // A hitch drops the steps it cannot catch up on rather than spiraling
        _carry = 0f;
        return RailConfig.MaxStepsPerFrame;
    }

    /// <summary>How far past the last step the frame is, 0..1 of a step: the draw's blend from the step before.</summary>
    public float Blend => Math.Clamp(_carry / StepSeconds, 0f, 1f);
}
