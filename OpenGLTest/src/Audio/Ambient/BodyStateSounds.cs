using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Status;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// What becomes of the bodies near the listener, heard: a status effect taking hold of a player or a mob, its hurting ticks
/// and its wearing off, and a dead player breathing again. Read off the effect masks and the deaths every side mirrors, so
/// nothing is sent; a mirror has no timers, so the ticks are counted here from when the effect was seen. An effect that is
/// only a mark (soaked) is silent, a player first seen brings no sound for what they already carry, and dying drops every
/// effect without one. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class BodyStateSounds(World world)
{
    private sealed class Body
    {
        public uint Mask;
        public bool Dead;
        public bool Seen;
        public float TickIn;
    }

    private readonly Dictionary<object, Body> _bodies = [];
    private readonly List<object> _gone = [];

    /// <summary>One frame of every body near <paramref name="listener"/>.</summary>
    internal void Tick(float deltaTime, Vector3 listener)
    {
        foreach (var body in _bodies.Values) body.Seen = false;

        var camera = world.Camera;
        FollowPlayer(camera, camera.Effects?.Mask ?? 0, camera.IsDead, camera.Position, deltaTime, listener);
        foreach (var remote in world.Others.Players)
            FollowPlayer(remote, remote.Effects.Mask, remote.IsDead, remote.Eye, deltaTime, listener);
        foreach (var mob in world.Mobs)
        {
            var mask = mob.IsDying ? 0 : mob.Effects.Mask;
            if (!_bodies.TryGetValue(mob, out var body))
            {
                if (mask == 0) continue;
                _bodies[mob] = body = new Body();
            }
            if (mob.IsDying) body.Mask = 0;
            Hear(body, mask, mob.Position, AudioConfig.MobEffectVolume, deltaTime, listener);
            body.Seen = mask != 0;
        }

        _gone.Clear();
        foreach (var (key, body) in _bodies)
            if (!body.Seen) _gone.Add(key);
        foreach (var key in _gone) _bodies.Remove(key);
    }

    private void FollowPlayer(object key, uint mask, bool dead, Vector3 at, float deltaTime, Vector3 listener)
    {
        if (!_bodies.TryGetValue(key, out var body)) _bodies[key] = body = new Body { Mask = mask, Dead = dead };
        body.Seen = true;
        if (body.Dead && !dead) world.Sounds.PlayAt(SfxLibrary.RespawnGroup, at);
        // The respawn clears what the death left; the breath coming back is the only sound of it
        if (dead || body.Dead) body.Mask = mask;
        body.Dead = dead;
        if (!dead) Hear(body, mask, at, 1f, deltaTime, listener);
    }

    // At most one sound a frame a body: several effects at once (a spell's) are one event to the ear, and one pulse goes on
    // for all that hurt, at the pace of the quickest
    private void Hear(Body body, uint mask, Vector3 at, float volume, float deltaTime, Vector3 listener)
    {
        var (gained, lost) = (mask & ~body.Mask, body.Mask & ~mask);
        body.Mask = mask;
        if (Vector3.DistanceSquared(at, listener) > AudioConfig.EffectRangeBlocks * AudioConfig.EffectRangeBlocks) return;
        if (Heard(gained, harms: true) != null) Play(SfxLibrary.EffectHarmGroup, at, volume);
        else if (Heard(gained, harms: false) != null) Play(SfxLibrary.EffectBoonGroup, at, volume);
        else if (Heard(lost, harms: null) != null) Play(SfxLibrary.EffectEndGroup, at, volume);

        if (Quickest(mask) is not { TickSfx: { } tick } hurting)
        {
            body.TickIn = 0f;
            return;
        }
        var every = System.MathF.Max(hurting.TickSeconds, AudioConfig.EffectTickMinSeconds);
        if (body.TickIn <= 0f) body.TickIn = every;
        body.TickIn -= deltaTime;
        if (body.TickIn <= 0f) Play(tick, at, volume);
    }

    private void Play(string group, Vector3 at, float volume) =>
        world.Sounds.PlayAt(group, at, volume: volume, range: AudioConfig.EffectRangeBlocks);

    private static StatusEffect? Heard(uint mask, bool? harms)
    {
        for (var id = 0; mask != 0; id++, mask >>= 1)
            if ((mask & 1) != 0 && StatusEffectRegistry.ById(id) is { } effect && (effect.Harms || effect.IsBoon)
                && (harms is not { } wanted || effect.Harms == wanted))
                return effect;
        return null;
    }

    private static StatusEffect? Quickest(uint mask)
    {
        StatusEffect? quickest = null;
        for (var id = 0; mask != 0; id++, mask >>= 1)
            if ((mask & 1) != 0 && StatusEffectRegistry.ById(id) is { TickSfx: not null } effect
                && (quickest == null || effect.TickSeconds < quickest.TickSeconds))
                quickest = effect;
        return quickest;
    }
}
