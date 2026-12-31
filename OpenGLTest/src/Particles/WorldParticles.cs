using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Particles.Footprints;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Whips;

namespace VoxelEngine.Particles;

/// <summary>
/// The cosmetic particle and trail systems of a world and their frame, the singleplayer one and a client's alike: what
/// <see cref="AmbientEffects"/>, the edits and the strikes spawn into and <see cref="Rendering.WorldRenderer"/> draws. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldParticles
{
    private readonly World _world;
    private readonly Simulation.Tapping.TapDrips _tapDrips = new();
    private ChunkManager _chunks = null!;
    // Null on a headless server
    private FallSpray? _fallSpray;

    /// <summary>The leaves shaken loose and falling.</summary>
    internal LeafParticleSystem Leaves { get; } = new();

    /// <summary>The chips flying off worked and broken blocks.</summary>
    internal BlockDebrisSystem Debris { get; } = new();

    /// <summary>The dust landings kick up.</summary>
    internal GroundDust Dust { get; } = new();

    /// <summary>The milk running on this screen.</summary>
    internal Simulation.Milking.MilkStream MilkStream { get; } = new();

    /// <summary>The subtle footsteps of the player and the walking mobs.</summary>
    internal Footsteps Footsteps { get; } = new();

    /// <summary>The footprints those steps leave on the ground (cosmetic; none on a headless server).</summary>
    internal FootprintSystem Footprints { get; } = new();

    /// <summary>Embers and smoke over exposed lava: a separately tuned instance so a lava lake never
    /// competes with campfires for spawn rate or ring slots.</summary>
    internal FireParticleSystem LavaFire { get; } = new(ParticleConfig.LavaEmberPerSecond,
        ParticleConfig.LavaSmokePerSecond, ParticleConfig.LavaParticleMax,
        new Vector3(0.5f, FluidState.SourceHeight, 0.5f));

    /// <summary>Torch flames: a third instance with tiny, tight particles spawned exactly at each flame point
    /// (Chunk.FlamePoints, already world-exact, so no spawn offset).</summary>
    internal FireParticleSystem TorchFire { get; } = new(ParticleConfig.TorchEmberPerSecond,
        ParticleConfig.TorchSmokePerSecond, ParticleConfig.TorchParticleMax, Vector3.Zero,
        ParticleConfig.TorchFlameJitter, ParticleConfig.TorchFlameScale, ParticleConfig.TorchWidth);

    /// <summary>The bubbles under water.</summary>
    internal BubbleParticleSystem Bubbles { get; } = new();

    /// <summary>The glowing arcs behind swinging blades, the local player's and the remote players'; cosmetic.</summary>
    internal SliceTrailSystem SliceTrails { get; } = new();

    /// <summary>The lashes of every whip in hand, the local player's and the remote ones'; fed outside server mode.</summary>
    internal WhipLashes Whips { get; } = new();

    /// <summary>The free particles of fires and effects (embers, smoke, glints, a heal aura).</summary>
    internal FireParticleSystem Fire { get; } = new();

    /// <summary>The blocks falling apart as they break.</summary>
    internal BlockCrumbles Crumbles { get; private set; } = null!;

    internal WorldParticles(World world) => _world = world;

    /// <summary>Gives the systems the chunks they collide with, built after the local player who already holds the dust; once,
    /// before the first frame.</summary>
    internal void BindChunks(ChunkManager chunks)
    {
        _chunks = chunks;
        Crumbles = new BlockCrumbles(chunks, Debris, () => _world.Camera.Position, _world.IsServerMode);
        if (!_world.IsServerMode) _fallSpray = new FallSpray(chunks, Fire, _world.Sounds);
    }

    /// <summary>Moves the leaves, the chips and the crumbling blocks.</summary>
    internal void UpdateAir(float deltaTime)
    {
        Leaves.Update(deltaTime, _world.Camera.RenderEye, _chunks, windTime: _world.Clock.LightingTime);
        Debris.Update(deltaTime, _chunks);
        Crumbles.Update(deltaTime);
    }

    /// <summary>Moves the latex drips, the waterfalls' spray and the milk; cosmetic, so never on a server.</summary>
    internal void UpdateDrips(float deltaTime)
    {
        if (_world.IsServerMode) return;
        _tapDrips.Update(deltaTime, _world);
        _fallSpray?.Update(deltaTime, _world.Camera.RenderEye);
        MilkStream.Update(deltaTime, _world);
    }

    /// <summary>Gathers the frame's fires and moves their embers and smoke, then the bubbles and the footprints.</summary>
    internal void UpdateFires(float deltaTime)
    {
        _world.Ambient.GatherStationFires(deltaTime);
        _world.Ambient.AddGoblinTorches();
        // The lighting clock (window time plus VOXEL_TIME), so the smoke blows the way the leaves lean
        var wind = Wind.Direction(_world.Clock.LightingTime);
        Fire.Update(deltaTime, _world.Ambient.FireCells, _world.Camera.RenderEye, wind: wind);
        // A client draws no embers over lava
        if (!_world.IsClientMode)
        {
            _world.Ambient.GatherLavaVents(_world.Camera.RenderEye);
            LavaFire.Update(deltaTime, _world.Ambient.LavaVents, _world.Camera.RenderEye, wind: wind);
            // Hot springs steam while the eye is in range; cosmetic, so never on a server
            if (!_world.IsServerMode)
                _world.Ambient.UpdateSpringSteam(deltaTime, _world.Camera.RenderEye);
        }
        _world.Ambient.UpdateTorchFlames(deltaTime, wind);
        _world.Ambient.UpdateBubbles(deltaTime);
        Footprints.Update(deltaTime, _chunks);
    }

    /// <summary>The falling cubes that settled this frame.</summary>
    internal void TakeBlockLandings(IReadOnlyList<FallingBlockLanding> landings)
    {
        // A cube that settled thuds like the block set down, and throws a skirt of its own chips (cosmetic, so never
        // on a server)
        foreach (var landing in landings)
        {
            if (BlockType.PlaceSfxOf(landing.BlockId) is { } thud) _world.Sounds.PlayAt(thud, landing.Cell + new Vector3(0.5f));
            if (!_world.IsServerMode)
                GroundDust.LandBlock(landing.Cell, landing.BlockId, landing.FallBlocks, landing.Submerged, Debris,
                    _chunks.ColumnSource);
        }
    }

    /// <summary>Feeds the slice trails and the whips' lashes right after the remote players moved, from the same eye, look and
    /// back offset the held item is drawn with; cosmetic, so never on a server.</summary>
    internal void UpdateHeldTrails(float deltaTime)
    {
        if (_world.IsServerMode)
            return;
        var held = _world.LocalPlayer.HasHeld ? ItemRegistry.TryGet(_world.LocalPlayer.HeldId) : null;
        SliceTrails.Update(_world.Clock.Now, _world.Player, held, _world.Camera.Position, _world.Camera.PlayerYaw, _world.Camera.Pitch,
            HeldItemPose.BackOffset(_world.Camera.ShoulderBlend), _world.Others.Players);
        Whips.Update(deltaTime, _world, held);
    }
}
