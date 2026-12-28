using System;
using VoxelEngine.Electricity;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Voices;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player.Grapple;

namespace VoxelEngine.Audio;

/// <summary>
/// The sounds each side makes for itself from what it already shows, with nothing sent: the skeletons' rattle and the
/// wildlife's calls, the voices the entity files give their mobs, the hum of the electric machines and the ropes of the
/// grappling hooks. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class WorldVoices
{
    private readonly World _world;
    private readonly SkeletonRattle _skeletonRattle;
    private readonly WildlifeCalls[] _wildlifeCalls;
    private readonly MobVoices _mobs;
    private readonly MachineHums _machines;
    private readonly GrappleSounds _hooks;

    internal WorldVoices(World world)
    {
        _world = world;
        _skeletonRattle = new SkeletonRattle((group, at) => world.Sounds.PlayAt(group, at), Random.Shared);
        _wildlifeCalls = WildlifeCallSet.Build((group, at) => world.Sounds.PlayAt(group, at), Random.Shared);
        _mobs = new MobVoices(world.Sounds, Random.Shared);
        _machines = new MachineHums(world);
        _hooks = new GrappleSounds(world, Random.Shared);
    }

    /// <summary>One frame, after the bodies moved.</summary>
    internal void Tick(float deltaTime)
    {
        var listener = _world.Camera.Position;
        _skeletonRattle.Tick(deltaTime, _world.Skeletons, listener);
        foreach (var calls in _wildlifeCalls)
            calls.Tick(deltaTime, _world.Wildlife, listener);
        _mobs.Tick(deltaTime, _world.Mobs, listener);
        _machines.Tick(deltaTime, listener);
        _hooks.Tick(deltaTime);
    }
}
