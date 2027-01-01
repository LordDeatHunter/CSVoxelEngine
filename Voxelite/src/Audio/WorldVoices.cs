using System;
using VoxelEngine.Audio.Ambient;
using VoxelEngine.Electricity;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Voices;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player.Grapple;

namespace VoxelEngine.Audio;

/// <summary>
/// The sounds each side makes for itself from what it already shows, with nothing sent: the skeletons' rattle and the
/// wildlife's calls, the voices the entity files give their mobs, the loops of the machines and stations, the ropes of
/// the grappling hooks, the lines of the anglers, the books in hand and what becomes of the bodies near. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class WorldVoices
{
    private readonly World _world;
    private readonly SkeletonRattle _skeletonRattle;
    private readonly WildlifeCallSet _wildlifeCalls;
    private readonly MobVoices _mobs;
    private readonly MachineHums _machines;
    private readonly GrappleSounds _hooks;
    private readonly StationLoops _stations;
    private readonly FishingSounds _lines;
    private readonly BookSounds _books;
    private readonly BodyStateSounds _bodies;
    private readonly FireMobSounds _fireMobs;
    private readonly FellSounds _fells;

    internal WorldVoices(World world)
    {
        _world = world;
        _skeletonRattle = new SkeletonRattle((group, at) => world.Sounds.PlayAt(group, at), Random.Shared);
        _wildlifeCalls = new WildlifeCallSet(world.Sounds, Random.Shared);
        _mobs = new MobVoices(world.Sounds, Random.Shared);
        _machines = new MachineHums(world);
        _hooks = new GrappleSounds(world, Random.Shared);
        _stations = new StationLoops(world);
        _lines = new FishingSounds(world);
        _books = new BookSounds(world);
        _bodies = new BodyStateSounds(world);
        _fireMobs = new FireMobSounds(world);
        _fells = new FellSounds(world);
    }

    /// <summary>One frame, after the bodies moved.</summary>
    internal void Tick(float deltaTime)
    {
        var listener = _world.Camera.Position;
        _skeletonRattle.Tick(deltaTime, _world.Populations.Skeletons, listener);
        _wildlifeCalls.Tick(deltaTime, _world.Populations.Wildlife, listener);
        _mobs.Tick(deltaTime, _world.Mobs, listener, _world.Camera.Ride?.Mount);
        _machines.Tick(deltaTime, listener);
        _hooks.Tick(deltaTime);
        _stations.Tick(listener);
        _lines.Tick(deltaTime);
        _books.Tick();
        _bodies.Tick(deltaTime, listener);
        _fireMobs.Tick();
        _fells.Tick(deltaTime);
    }
}
