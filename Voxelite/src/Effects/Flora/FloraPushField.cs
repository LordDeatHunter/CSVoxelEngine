using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI;

namespace VoxelEngine.Effects.Flora;

/// <summary>
/// The bodies that push plants this frame as the world and shadow vertex shaders take them, GL-free: two vec4 each
/// (<see cref="At"/>, <see cref="Bodies"/>), the nearest <see cref="FloraPushConfig.MaxBodies"/> to the eye. Each one's
/// strength eases in once it is there and out from where it last stood once it is gone, was put somewhere else or nearer
/// ones took its place, so no plant ever snaps. <see cref="Update(World, float)"/> runs once a frame before the frame
/// uniforms are uploaded.
/// </summary>
public sealed class FloraPushField
{
    private struct Slot
    {
        public FloraBody Body;
        public float Eased;
        public bool Used, Here;
    }

    private readonly Slot[] _slots = new Slot[FloraPushConfig.MaxBodies];
    private readonly (FloraBody Body, float DistanceSquared)[] _nearest = new (FloraBody, float)[FloraPushConfig.MaxBodies];
    private readonly Vector4[] _at = new Vector4[FloraPushConfig.MaxBodies];
    private readonly Vector4[] _bodies = new Vector4[FloraPushConfig.MaxBodies];
    private int _nearCount;
    private readonly List<FloraBody> _gathered = [];

    /// <summary>Bodies pushing this frame.</summary>
    public int Count { get; private set; }

    /// <summary>Middle x, feet y, middle z and radius of each (<c>uFloraPushAt</c>).</summary>
    public ReadOnlySpan<Vector4> At => _at.AsSpan(0, Count);

    /// <summary>Height and strength 0..1 of each (<c>uFloraPushBody</c>).</summary>
    public ReadOnlySpan<Vector4> Bodies => _bodies.AsSpan(0, Count);

    /// <summary>The ground any of them reaches: lowest x and z, highest x and z (<c>uFloraPushBounds</c>).</summary>
    public Vector4 Bounds { get; private set; }

    /// <summary>How far a plant may lean out of its chunk's box this frame, for the frustum culls.</summary>
    public float LeanReach => Count > 0 ? FloraPush.MaxLeanBlocks : 0f;

    /// <summary>Takes this frame's bodies of <paramref name="world"/> at the level the settings hold.</summary>
    internal void Update(World world, float deltaTime)
    {
        FloraBodies.Gather(GameSettings.FloraPush, world.Camera, world.Others.Players, world.Mobs, _gathered);
        Update(_gathered, world.Camera.RenderEye, deltaTime);
    }

    /// <summary>Takes this frame's <paramref name="bodies"/> for a view from <paramref name="eye"/>.</summary>
    public void Update(IReadOnlyList<FloraBody> bodies, Vector3 eye, float deltaTime)
    {
        PickNearest(bodies, eye);
        foreach (ref var slot in _slots.AsSpan())
            slot.Here = slot.Used && Follow(ref slot);

        // What is left on the list is new here; it waits for a place while all of them are still easing out
        var next = 0;
        foreach (ref var slot in _slots.AsSpan())
        {
            if (slot.Used || next >= _nearCount) continue;
            slot = new Slot { Body = _nearest[next++].Body, Used = true, Here = true };
        }

        Ease(deltaTime / FloraPushConfig.EaseSeconds);
        Pack();
    }

    // Lists the nearest bodies in view, nearest first
    private void PickNearest(IReadOnlyList<FloraBody> bodies, Vector3 eye)
    {
        _nearCount = 0;
        for (var i = 0; i < bodies.Count; i++)
        {
            var distance = Vector3.DistanceSquared(bodies[i].Feet, eye);
            if (!(distance <= FloraPushConfig.ViewBlocks * FloraPushConfig.ViewBlocks)) continue;
            if (_nearCount < _nearest.Length) _nearCount++;
            else if (distance >= _nearest[^1].DistanceSquared) continue;
            var place = _nearCount - 1;
            for (; place > 0 && _nearest[place - 1].DistanceSquared > distance; place--)
                _nearest[place] = _nearest[place - 1];
            _nearest[place] = (bodies[i], distance);
        }
    }

    // Moves a slot to where its body is now and takes the body off the list; false for one that is not there any more, or
    // was put somewhere else
    private bool Follow(ref Slot slot)
    {
        for (var i = 0; i < _nearCount; i++)
        {
            var body = _nearest[i].Body;
            if (body.Owner != slot.Body.Owner) continue;
            if (Vector3.DistanceSquared(body.Feet, slot.Body.Feet)
                > FloraPushConfig.TeleportBlocks * FloraPushConfig.TeleportBlocks) return false;
            slot.Body = body;
            _nearCount--;
            Array.Copy(_nearest, i + 1, _nearest, i, _nearCount - i);
            return true;
        }

        return false;
    }

    private void Ease(float step)
    {
        foreach (ref var slot in _slots.AsSpan())
        {
            slot.Eased = MathUtils.Clamp01(slot.Eased + (slot.Here ? step : -step));
            if (!slot.Here && slot.Eased <= 0f) slot = default;
        }
    }

    private void Pack()
    {
        Count = 0;
        var low = new Vector2(float.MaxValue);
        var high = new Vector2(float.MinValue);
        foreach (ref readonly var slot in _slots.AsSpan())
        {
            if (slot.Eased <= 0f) continue;
            var body = slot.Body;
            _at[Count] = new Vector4(body.Feet, body.Radius);
            _bodies[Count] = new Vector4(body.Height,
                MathUtils.SmoothStep(0f, 1f, slot.Eased) * FloraPush.StrengthOf(body.Radius, body.Height), 0f, 0f);
            Count++;
            var middle = new Vector2(body.Feet.X, body.Feet.Z);
            var reach = new Vector2(body.Radius + FloraPushConfig.ReachBlocks);
            low = Vector2.Min(low, middle - reach);
            high = Vector2.Max(high, middle + reach);
        }

        Bounds = Count > 0 ? new Vector4(low, high.X, high.Y) : default;
    }
}
