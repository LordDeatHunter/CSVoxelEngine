using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Voices;

/// <summary>
/// Plays the voices the entity files give their mobs (<see cref="EntityVoice"/>): the calls between fights, a loop round a
/// mob that hums, and the sounds of the action clips. All of it is read off the bodies this side shows, a client's mirrors
/// play the same clips as the server's mobs, so every player hears the same with nothing sent. Never built on a headless
/// server. Main thread only.
/// </summary>
internal sealed class MobVoices(WorldSounds sounds, Random random)
{
    // A clip already this far along when its mob is first seen was heard before it came into view
    private const float FreshClipSeconds = 0.25f;

    private sealed class Heard
    {
        public int Plays;
        public float Seconds;
        public long Tick;
    }

    private readonly Dictionary<RiggedMob, Heard> _heard = [];
    private readonly VoiceCrowd _crowd = new();
    private readonly Dictionary<EntityType, AmbientCallTimer> _timers = [];
    private readonly Dictionary<EntityType, (Vector3 At, float DistanceSquared)> _nearest = [];
    private long _tick;

    /// <summary>One frame of the voices of <paramref name="mobs"/>, heard from <paramref name="listener"/>, whose
    /// player rides <paramref name="mount"/> or nothing.</summary>
    public void Tick(float deltaTime, IReadOnlyList<Mob> mobs, Vector3 listener, Animal? mount)
    {
        _tick++;
        _crowd.Tick(deltaTime);
        _nearest.Clear();
        var followed = 0;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.Type.Voice is not { } voice || mob.IsDying) continue;
            var distanceSquared = Vector3.DistanceSquared(mob.Position, listener);
            if (voice.Hum is { } hum) sounds.Hold(hum.Sfx, mob.Position, hum.Volume, hum.Range);
            if (voice.Wings is { } wings && mob is FlyingAnimal flyer)
                WingBeats.Hold(sounds, wings, flyer, ridden: ReferenceEquals(flyer, mount));
            if (voice.Idle is { } idle) NoteCaller(mob, idle, distanceSquared);
            if (voice.Clips.Count == 0 || mob is not RiggedMob rigged) continue;
            followed++;
            Follow(rigged, voice.Clips, distanceSquared);
        }
        // A mob gone from the world is forgotten
        if (_heard.Count > followed)
            foreach (var (mob, heard) in _heard)
                if (heard.Tick != _tick) _heard.Remove(mob);
        Call(deltaTime);
    }

    private void NoteCaller(Mob mob, IdleCall idle, float distanceSquared)
    {
        if (!_timers.ContainsKey(mob.Type)) _timers[mob.Type] = new AmbientCallTimer(random, idle.MinSeconds, idle.MaxSeconds);
        if (distanceSquared > idle.Range * idle.Range || mob is Animal { IsAsleep: true }) return;
        if (_nearest.TryGetValue(mob.Type, out var best) && best.DistanceSquared <= distanceSquared) return;
        _nearest[mob.Type] = (mob.Position, distanceSquared);
    }

    private void Call(float deltaTime)
    {
        foreach (var (type, timer) in _timers)
            if (timer.Tick(deltaTime) && _nearest.TryGetValue(type, out var caller) && type.Voice?.Idle is { } idle)
                sounds.PlayAt(idle.Sfx, caller.At, volume: idle.Volume);
    }

    // Plays what the running clip passed since the last tick
    private void Follow(RiggedMob mob, IReadOnlyList<ClipSound> clips, float distanceSquared)
    {
        var animation = mob.Animation;
        var now = animation.ActionSeconds;
        if (!_heard.TryGetValue(mob, out var heard))
            _heard[mob] = heard = new Heard
            {
                Plays = animation.ActionCount,
                Seconds = now <= FreshClipSeconds ? -1f : now,
            };
        heard.Tick = _tick;
        if (heard.Plays != animation.ActionCount)
        {
            heard.Plays = animation.ActionCount;
            heard.Seconds = -1f;
        }
        if (animation.Action is not { } action) return;
        var inEarshot = distanceSquared < AudioConfig.SfxRangeBlocks * AudioConfig.SfxRangeBlocks;
        foreach (var clip in clips)
            if (inEarshot && clip.Seconds > heard.Seconds && clip.Seconds <= now
                && string.Equals(clip.Clip, action.Name, StringComparison.OrdinalIgnoreCase)
                && (clip.Attack is not { } attack || mob is RealmMob { CurrentVariant: var variant } && variant == attack))
                sounds.PlayAt(clip.Sfx, mob.Position, volume: clip.Volume * _crowd.Join(clip.Sfx, mob), pitch: clip.Pitch);
        heard.Seconds = now;
    }
}
