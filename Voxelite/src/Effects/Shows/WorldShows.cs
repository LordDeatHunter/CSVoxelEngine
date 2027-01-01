using VoxelEngine.Chunks;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Collapse;
using VoxelEngine.Particles.Garden;
using VoxelEngine.Particles.Sandworms;


namespace VoxelEngine.Effects.Shows;

/// <summary>
/// The staged effects a player sees round the bosses, dungeons and gardens (the sandworm's sand, a tower's collapse, its dome, a
/// statue breaking, a garden's gates and channels, the dungeon strip), each built from what this side knows. Cosmetic, so a
/// headless server has none. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldShows
{
    private readonly World _world;

    /// <summary>The sandworm's cosmetic show and its sounds.</summary>
    internal SandwormEffects WormEffects { get; }

    /// <summary>A defeated tower's collapse show: rubble chips, thrown blocks and the rumble.</summary>
    internal TowerCollapseEffects CollapseEffects { get; }

    /// <summary>The show of a garden statue breaking.</summary>
    internal StatueCrumbleEffects StatueCrumbles { get; }

    /// <summary>The shockwave and sounds of a tower floor being conquered.</summary>
    internal FloorConqueredEffects ConqueredEffects { get; }

    /// <summary>The slab of a burial chamber sliding shut and open.</summary>
    internal Effects.Pyramid.ChamberSealEffects ChamberSeals { get; }

    /// <summary>The show of a defeated tower's altar dissolving the forcefield and of the tower trembling after it.</summary>
    internal Effects.Tower.TowerDomeEffects DomeEffects { get; }

    /// <summary>The Lost Gardens' puzzles' stars, dust and scratching.</summary>
    private readonly GardenPuzzleEffects _puzzleEffects;

    /// <summary>The Lost Gardens' gates, vines and small keys as this side shows them.</summary>
    internal Effects.Garden.GardenEffects GardenEffects { get; }

    /// <summary>The local player's dungeon strip.</summary>
    internal Effects.Dungeons.DungeonHud DungeonHud { get; }

    /// <summary>The Lost Gardens' root channels as this side shows them.</summary>
    internal Effects.Garden.ChannelEffects ChannelEffects { get; }

    internal WorldShows(World world, ChunkManager chunks, BlockDebrisSystem debris, FireParticleSystem fire,
        LeafParticleSystem leaves)
    {
        _world = world;
        var landmarks = world.Landmarks;
        WormEffects = new SandwormEffects(world, debris, chunks, world.Ambient.Heave, world.Ambient.Sprites);
        CollapseEffects = new TowerCollapseEffects(world.Camera, debris, chunks, landmarks.Towers);
        StatueCrumbles = new StatueCrumbleEffects(world.Camera, debris, chunks, landmarks.Statues);
        ConqueredEffects = new FloorConqueredEffects(world.Camera, landmarks.Towers, world.Sounds);
        ChamberSeals = new Effects.Pyramid.ChamberSealEffects(world.Camera, debris, chunks);
        DomeEffects = new Effects.Tower.TowerDomeEffects(world.Camera, landmarks.Towers, world.Sounds, fire,
            new Effects.Tower.TowerTremorEffects(world.Camera, landmarks.Towers, chunks, world.Sounds, fire, debris, () => world.Clock.LightingTime));
        _puzzleEffects = new GardenPuzzleEffects(world, chunks, fire, debris);
        GardenEffects = new Effects.Garden.GardenEffects(world.Camera, chunks, landmarks.Gardens, world.Sounds, fire, leaves,
            () => world.Angling.LocalAnglerId, at => DungeonHud.Strip.FlyKey(at));
        ChannelEffects = new Effects.Garden.ChannelEffects(world, chunks, fire, debris, leaves);
        landmarks.Gardens.Shown += GardenEffects.Play;
        DungeonHud = new Effects.Dungeons.DungeonHud(world.Camera, world.DungeonReadouts);
    }

    /// <summary>Plays the shows on by one frame; a client's mirrored towers and puzzles move on with them.</summary>
    internal void Update(float deltaTime)
    {
        WormEffects.Update(deltaTime, _world.Populations.Sandworms);
        CollapseEffects.Update(deltaTime);
        StatueCrumbles.Update(deltaTime);
        ConqueredEffects.Update(deltaTime);
        ChamberSeals.Update(deltaTime);
        if (_world.IsClientMode) _world.Landmarks.Towers.AnimateMirrors(deltaTime);
        DomeEffects.Update(deltaTime);
        if (_world.IsClientMode) _world.Landmarks.Puzzles.UpdateMirror(deltaTime, _world.Camera.Position);
        _puzzleEffects.Update(deltaTime);
        GardenEffects.Update(deltaTime);
        DungeonHud.Update(deltaTime);
        ChannelEffects.Update(deltaTime);
        _world.Camera.Scene.Update(deltaTime);
    }
}
