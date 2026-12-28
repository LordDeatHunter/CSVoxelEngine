using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Content;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Effects.Tower;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Juice;
using VoxelEngine.Mires;
using VoxelEngine.Particles.Collapse;
using VoxelEngine.Particles.Foam;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.LavaStirs;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Particles.Swarms;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.Status;

namespace VoxelEngine.Particles;

/// <summary>
/// The world's ambient effects: the burning cells the fire particles and the warm point lights
/// share (<see cref="FireCells"/>), steam off hardening lava and hot springs, the embers over
/// lava vents, the torch flames, the particles of the mobs' status effects, the corpse blooms' miasma, the cave biome motes, the full-draw
/// shots and tower altars drawn with sprite particles (<see cref="Sprites"/>), the local player's
/// bubbles, the water splashes of every body and the camera shake of a blast. Never gameplay: nothing here changes the simulation. The fire-cell
/// and lava-vent gathers run on a headless server too, while the splashes, bubbles and torch flames
/// skip it. Owned by <see cref="World"/>, which keeps the particle systems it feeds and draws them;
/// main thread only.
/// </summary>
internal sealed class AmbientEffects
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly FireParticleSystem _fire;
    private readonly FireParticleSystem _torchFire;
    private readonly BubbleParticleSystem _bubbles;
    private readonly UnderwaterAmbience _underwater = new();
    private readonly BlockDebrisSystem _debris;
    private readonly DropManager _dropManager;
    private readonly FallingBlockManager _falling;
    private readonly TntManager _tntManager;
    private readonly List<Mob> _mobs;
    private readonly List<ThrownProjectile> _projectiles;
    private readonly bool _serverMode;
    private readonly CampfireManager _campfires;
    private readonly KilnManager _kilns;
    private readonly FurnaceEffects _furnaces;
    private readonly ProjectileTrails _trails;
    private readonly ChargedShotTrails _shots;
    private readonly ParticleEmitter _emitter;
    // The roof altars' wait, ritual and arrival; null on a headless server
    private readonly AltarRitualEffects? _ritual;
    private readonly GoblinManager? _goblins;
    // The Magma Elemental's smash and its boulders; null on a headless server
    private readonly VolcanoBossEffects? _volcano;
    // The yeti's slam, roar and boulders; null on a headless server
    private readonly FrostMobEffects? _frost;
    private readonly TRexEffects? _trexes;
    private readonly BearEffects? _bears;
    // The crumbs off a galeraptor's aimed boulder and its breaking up; null on a headless server
    private readonly RaptorEffects? _raptors;
    // The garden bosses' roots, waves and falling boulders; null on a headless server
    private readonly GardenBossEffects? _gardenBosses;
    // The pharaohs' sand, light and curses; null on a headless server
    private readonly PharaohEffects? _pharaohs;
    // The insects weapons call; null on a headless server
    private readonly SwarmFlock? _swarms;
    // The forest ents' creaks, their waking and their blows; null on a headless server
    private readonly EntEffects? _ents;
    // The Lost Garden mobs' cracks, blows and shots; null on a headless server
    private readonly GardenMobEffects? _gardenMobs;
    // The steam and hiss of a mob water hurts; null on a headless server
    private readonly WaterScaldEffects? _scalds;
    private readonly HotMetalQuenchEffects? _quenches;
    private readonly WaterFoam? _foam;

    private Camera Camera => _world.Camera;

    internal AmbientEffects(World world, ChunkManager chunkManager, FireParticleSystem fire, FireParticleSystem torchFire,
        BubbleParticleSystem bubbles, BlockDebrisSystem debris, DropManager dropManager, FallingBlockManager falling,
        TntManager tntManager, List<Mob> mobs, List<ThrownProjectile> projectiles, bool serverMode,
        CampfireManager campfires, KilnManager kilns, GoblinManager? goblins)
    {
        _world = world;
        _chunkManager = chunkManager;
        _fire = fire;
        _torchFire = torchFire;
        _bubbles = bubbles;
        _debris = debris;
        _dropManager = dropManager;
        _falling = falling;
        _tntManager = tntManager;
        _mobs = mobs;
        _projectiles = projectiles;
        _serverMode = serverMode;
        _campfires = campfires;
        _kilns = kilns;
        _goblins = goblins;
        _furnaces = new FurnaceEffects(fire, kilns, world.Smithing.Bloomeries, world.Smithing.CokeOvens, world.CharcoalPiles);
        _blockFires = new BlockFireEffects(fire, world.Fires, world.Sounds);
        Sprites = new SpriteParticleSystem { BrightnessAt = SpriteBrightness };
        _emitter = new ParticleEmitter(fire, Sprites);
        _trails = new ProjectileTrails(_emitter);
        _shots = new ChargedShotTrails(Sprites);
        if (!serverMode) _ritual = new AltarRitualEffects(world, Sprites);
        if (!serverMode) _volcano = new VolcanoBossEffects(world, debris, chunkManager, projectiles, LavaStirs);
        if (!serverMode)
        {
            _frost = new FrostMobEffects(world, debris, chunkManager, Heave, projectiles);
            _trexes = new TRexEffects(world, debris, chunkManager, Heave, projectiles);
            _bears = new BearEffects(world, debris, chunkManager);
        }
        if (!serverMode) _raptors = new RaptorEffects(debris, world.Sounds, projectiles);
        if (!serverMode) _gardenBosses = new GardenBossEffects(world, debris, chunkManager, Heave, Sprites);
        if (!serverMode) _pharaohs = new PharaohEffects(world, debris, chunkManager, Sprites);
        if (!serverMode) _swarms = new SwarmFlock(world, chunkManager, Sprites);
        if (!serverMode) _ents = new EntEffects(world, debris, chunkManager, Heave, Sprites);
        if (!serverMode) _gardenMobs = new GardenMobEffects(world, debris);
        if (!serverMode)
        {
            _foam = new WaterFoam(chunkManager, SpriteBrightness,
                () => _world.EyeCaveBiome == CaveBiome.UnderJungle ? SkyConfig.UnderJungleWaterGlowColor : null);
            _scalds = new WaterScaldEffects(world, chunkManager, fire);
            _mires = new MireEffects(chunkManager, world.Sounds, debris);
            _mireBubbles = new MireBubbles(chunkManager, world.Sounds, Sprites);
            _quenches = new HotMetalQuenchEffects(world, chunkManager, fire, debris);
        }
    }

    /// <summary>The sprite particles of every effect here, drawn by <see cref="Rendering.WorldRenderer"/>.</summary>
    internal SpriteParticleSystem Sprites { get; }

    /// <summary>The puffs of foam where falls and streams meet flat water, drawn before <see cref="Sprites"/>.</summary>
    internal IReadOnlyList<Magic.Sprites.SpellSprite> FoamSprites() => _foam?.Sprites() ?? [];

    /// <summary>The beams of light a pharaoh's fight stands in its hall, drawn with the spell beams.</summary>
    internal IReadOnlyList<Magic.Beams.SpellBeam> BossBeams => _pharaohs?.Beams ?? [];

    /// <summary>The insects of the swarms weapons called, as they are drawn; null on a headless server.</summary>
    internal SwarmFlock? Swarms => _swarms;

    /// <summary>Moves the sprite particles on; run before the effects that put up this frame's. Never on a server.</summary>
    internal void UpdateSprites(float deltaTime)
    {
        var wind = Wind.Direction(_world.LightingTime);
        Sprites.Update(deltaTime, wind);
        _foam?.Update(deltaTime, wind, Camera.RenderEye);
    }

    // The light a chip or a wisp of air shows by: the sky's by the hour, or the blocks'
    private float SpriteBrightness(Vector3 at)
    {
        var light = EntityLight.Sample(_chunkManager, at);
        var day = MathUtils.Lerp(ParticleConfig.SpriteNightSky, 1f, 1f - DayCycle.NightFactor(_world.LightingTime));
        return MathUtils.Lerp(ParticleConfig.SpriteDarkBrightness, 1f, MathF.Max(light.Sun * day, light.Block));
    }

    /// <summary>Burning stations feed both hearth particles and warm point lights.</summary>
    internal IReadOnlyList<Vector3> FireCells => _fireCells;

    private readonly BlockFireEffects _blockFires;
    private readonly List<Vector3> _goblinTorches = [];
    private readonly List<Vector3> _fireCells = [];
    private readonly List<FireLight> _lightCells = [];

    /// <summary>The frame's moving and flickering lights: carried items, glowing bodies, burning stations and effects. A placed
    /// torch, lamp or lantern is not one: its light is baked into the chunks.</summary>
    internal IReadOnlyList<FireLight> LightCells
    {
        get
        {
            _lightCells.Clear();
            if (_world.LocalPlayer.LocalContext().Health?.IsDead != true)
            {
                if (Simulation.Lanterns.LanternManager.EmitsFrom(_world.Inventory, offhand: false) || HotMetals.IsHot(HeldBlockId(offhand: false)))
                    AddHeldLight(_world.Camera.Position, _world.Camera.PlayerYaw, _world.Camera.Pitch, _world.Player, offhand: false, HeldBlockId(offhand: false));
                if (Simulation.Lanterns.LanternManager.EmitsFrom(_world.Inventory, offhand: true) || HotMetals.IsHot(HeldBlockId(offhand: true)))
                    AddHeldLight(_world.Camera.Position, _world.Camera.PlayerYaw, _world.Camera.Pitch, _world.Player, offhand: true, HeldBlockId(offhand: true));
                AddBodyLight(_world.Camera.Position, _world.Camera.Effects);
            }
            foreach (var remote in _world.RemotePlayers)
            {
                if (!remote.IsDead) AddBodyLight(remote.Eye, remote.Effects);
                if (remote.HeldLit || HotMetals.IsHot(remote.HeldId)) AddHeldLight(remote.Eye, remote.Yaw, remote.Pitch, remote.Model, offhand: false, remote.HeldId);
                if (remote.OffhandLit || HotMetals.IsHot(remote.OffhandId)) AddHeldLight(remote.Eye, remote.Yaw, remote.Pitch, remote.Model, offhand: true, remote.OffhandId);
            }
            foreach (var drop in _world.Drops)
                if (HotMetals.IsHot(drop.BlockId))
                    _lightCells.Add(FireLight.HotMetal(drop.Position - Rendering.FrameLighting.FireLightOffset));
            foreach (var cell in _fireCells) _lightCells.Add(FireLight.Warm(cell));
            _blockFires.AppendLights(_lightCells);
            _world.GardenEffects?.AppendLights(_lightCells);
            _world.DomeEffects?.AppendLights(_lightCells);
            _ritual?.AppendLights(_lightCells);
            _gardenBosses?.AppendLights(_lightCells);
            foreach (var point in _goblinTorches) _lightCells.Add(FireLight.Warm(point - FireParticleSystem.SpawnOffset));
            // A glowing spell's motes light the cells around them while they last, on every side that draws them
            foreach (var body in _world.Circles.Board.Views)
                if (body.Shape == Magic.Arcana.Casting.SpellBodyShape.Mote)
                    _lightCells.Add(new FireLight(body.Position - Rendering.FrameLighting.FireLightOffset,
                        ColorSpace.SrgbToLinear(body.ColorSrgb), FieldTraitsConfig.GlowMoteLight));
            return _lightCells;
        }
    }

    // A radiant body (a self cast's glow) lights the cells around its chest
    private void AddBodyLight(Vector3 eye, StatusEffectSet? effects)
    {
        if (effects == null || effects.LightLinear == Vector3.Zero) return;
        _lightCells.Add(new FireLight(eye - Vector3.UnitY * 0.6f - Rendering.FrameLighting.FireLightOffset,
            effects.LightLinear, SelfCastConfig.RadiantLight));
    }

    private ushort HeldBlockId(bool offhand)
    {
        using var hand = _world.Inventory.UseHand(offhand);
        return _world.Inventory.SelectedBlockId;
    }

    private void AddHeldLight(Vector3 eye, float yaw, float pitch, Player.PlayerModel model, bool offhand, ushort heldId)
    {
        var hand = offhand ? model.GetOffhandAnchorMatrix(eye, yaw, 0f, pitch) : model.GetHandAnchorMatrix(eye, yaw, 0f, pitch);
        var point = Vector3.Transform(Vector3.Zero, hand);
        if (offhand ? model.HoldingOffhandLantern : model.HoldingLantern) point = Vector3.Transform(Vector3.Zero, Player.HeldItemPose.LanternMatrix(hand, yaw, offhand: offhand));
        // A torch held under water is out (a lantern's glass keeps its flame)
        if (BlockType.IsDoused(heldId) && BlockType.IsFluid(_chunkManager.GetBlockGlobal(
                MathUtils.FloorToInt(point.X), MathUtils.FloorToInt(point.Y), MathUtils.FloorToInt(point.Z))))
            return;
        var cell = point - Rendering.FrameLighting.FireLightOffset;
        _lightCells.Add(HotMetals.IsHot(heldId) ? FireLight.HotMetal(cell) : FireLight.OfBlock(cell, heldId));
    }

    /// <summary>Refills <see cref="_fireCells"/> with the lit campfires and kilns and, off a headless server, runs
    /// the furnaces' flue smoke and bellows blasts (<see cref="FurnaceEffects"/>); both update paths call it
    /// after the stations ticked and before the fire particles run.</summary>
    internal void GatherStationFires(float deltaTime)
    {
        using var _ = TraceRecorder.Zone("fires.stations");
        _fireCells.Clear();
        _fireCells.AddRange(_campfires.LitCells);
        _fireCells.AddRange(_kilns.LitCells);
        _fireCells.AddRange(_world.Smithing.Bloomeries.LitCells);
        _fireCells.AddRange(_world.Smithing.CokeOvens.LitCells);
        // A log pile that caught fire flames out of its top
        foreach (var pile in _world.CharcoalPiles.Piles.Values)
            if (pile.Phase == Simulation.Charcoal.CharcoalPilePhase.Burning)
                _fireCells.AddRange(pile.Tops);
        if (!_serverMode) _furnaces.Update(deltaTime, Camera.RenderEye);
        // The blocks on fire: their embers, smoke and collapse
        if (!_serverMode) _blockFires.Update(deltaTime, Camera.RenderEye);
    }

    /// <summary>Gathers lit goblin torches for the torch batch and point lights, right after
    /// <see cref="GatherStationFires"/>, in both update paths (a client's mirrors light their torch from the lighting clock).</summary>
    internal void AddGoblinTorches()
    {
        _goblinTorches.Clear();
        if (_goblins != null)
        {
            foreach (var goblin in _goblins.Goblins)
                if (goblin.TorchFlamePoint is { } flame)
                    _goblinTorches.Add(flame);
        }
    }

    /// <summary>The exposed hot-fluid vents the lava embers burn over this frame
    /// (<see cref="GatherLavaVents"/>).</summary>
    internal IReadOnlyList<Vector3> LavaVents => _lavaVents;

    private readonly List<Vector3> _lavaVents = [];
    private readonly List<(float dist2, Chunk chunk)> _lavaVentChunks = [];

    private readonly List<Vector3> _torchFlames = [];
    private readonly List<(float dist2, Chunk chunk)> _torchFlameChunks = [];
    private static readonly Comparison<(float dist2, Chunk chunk)> NearestVentChunkFirst =
        static (a, b) => a.dist2.CompareTo(b.dist2);

    private readonly List<Vector3> _springVents = [];
    private readonly List<(float DistanceSquared, Chunk Chunk)> _springVentChunks = [];
    private float _springSteamDebt;

    /// <summary>
    /// Puffs steam (smoke on the campfire particle instance, <see cref="FireParticleSystem.Puff"/>)
    /// off the top of each cell in <paramref name="cells"/> that contact hardening just turned solid,
    /// for at most <see cref="JuiceConfig.SteamPuffMaxCellsPerFrame"/> cells within
    /// <see cref="ParticleConfig.FireParticleRadius"/> of the eye. Cosmetic: singleplayer and a client.
    /// </summary>
    internal void PuffSteam(IReadOnlyList<Vector3> cells)
    {
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        var puffed = 0;
        for (var i = 0; i < cells.Count && puffed < JuiceConfig.SteamPuffMaxCellsPerFrame; i++)
        {
            var top = cells[i] + new Vector3(0.5f, 1.05f, 0.5f);
            if (Vector3.DistanceSquared(top, Camera.RenderEye) > reach) continue;
            _fire.Puff(top, JuiceConfig.SteamPuffSmoke, JuiceConfig.SteamPuffSpread,
                FireParticleKind.Steam);
            puffed++;
        }
    }

    /// <summary>
    /// The cloud boots' air jump of a body whose feet are at <paramref name="feet"/>: the poof sounds there and a flat
    /// ring of cloud puffs bursts out from under it (<see cref="FireParticleKind.Cloud"/>). The local player's
    /// <paramref name="own"/> poof plays centered. Cosmetic: singleplayer and a client, for the local player's own
    /// jump and for a remote player's (<see cref="Networking.NetPlayerAction.AirJump"/>).
    /// </summary>
    internal void AirJumpPoof(Vector3 feet, bool own)
    {
        if (_serverMode) return;
        if (own) _world.Sounds.Play(SfxLibrary.PoofGroup);
        else _world.Sounds.PlayAt(SfxLibrary.PoofGroup, feet);
        _fire.Puff(feet, JuiceConfig.AirJumpPoofCount, JuiceConfig.AirJumpPoofSpread, FireParticleKind.Cloud);
    }

    // The affected mobs and remote players within reach this frame, by squared distance to the eye (UpdateStatusParticles)
    private readonly List<(float dist2, Vector3 at, float size, StatusEffectSet effects)> _statusEmitters = [];
    private static readonly Comparison<(float dist2, Vector3 at, float size, StatusEffectSet effects)> NearestEmitterFirst =
        static (a, b) => a.dist2.CompareTo(b.dist2);

    /// <summary>
    /// Sheds the particles of the mobs' active status effects: every live mob (<see cref="World.Mobs"/>,
    /// the server's mirrors on a client) and every other player (<see cref="World.RemotePlayers"/>, a client's) with an
    /// effect, within <see cref="ParticleConfig.FireParticleRadius"/>
    /// of the eye, nearest first and at most <see cref="StatusEffectConfig.MaxParticleEmitters"/> of them,
    /// puffs each of its effects' particle kind (a burning mob's embers) on the campfire particle
    /// instance at about <see cref="StatusEffectConfig.ParticlesPerSecond"/> a second. A mob water is hurting steams
    /// and hisses too (<see cref="WaterScaldEffects"/>), hot metal in water boils it (<see cref="HotMetalQuenchEffects"/>). Cosmetic: singleplayer and a client, never a headless server.
    /// </summary>
    internal void UpdateStatusParticles(float deltaTime)
    {
        if (_serverMode || deltaTime <= 0f)
            return;
        var eye = Camera.RenderEye;
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        _scalds?.Update(deltaTime, _mobs, eye);
        _quenches?.Update(deltaTime, eye);
        _statusEmitters.Clear();
        for (var i = 0; i < _mobs.Count; i++)
        {
            var mob = _mobs[i];
            if (mob.IsDying || mob.Effects.Mask == 0) continue;
            var d2 = Vector3.DistanceSquared(mob.Position, eye);
            if (d2 <= reach)
                _statusEmitters.Add((d2, mob.Position, mob.BodyHalfExtent * 2f, mob.Effects));
        }
        // The viewer's own body sheds them too while it is seen (the shoulder view)
        if (Camera.ShoulderBlend > 0.5f && Camera.Effects is { Mask: not 0 } own)
            _statusEmitters.Add((0f, Camera.Position - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f), Camera.EyeHeight, own));
        var remotes = _world.RemotePlayers;
        for (var i = 0; i < remotes.Count; i++)
        {
            var remote = remotes[i];
            if (remote.IsDead || remote.Effects.Mask == 0) continue;
            // The body's middle, half a body below the eye
            var body = remote.Eye - new Vector3(0f, Camera.EyeHeight * 0.5f, 0f);
            var d2 = Vector3.DistanceSquared(body, eye);
            if (d2 <= reach)
                _statusEmitters.Add((d2, body, Camera.EyeHeight, remote.Effects));
        }

        if (_statusEmitters.Count > StatusEffectConfig.MaxParticleEmitters)
            _statusEmitters.Sort(NearestEmitterFirst);
        var emitters = Math.Min(_statusEmitters.Count, StatusEffectConfig.MaxParticleEmitters);
        var chance = StatusEffectConfig.ParticlesPerSecond * deltaTime;
        for (var i = 0; i < emitters; i++)
        {
            var (_, at, size, effects) = _statusEmitters[i];
            var mask = effects.Mask;
            for (var id = 0; id < StatusEffect.MaxKinds; id++)
            {
                if ((mask & (1u << id)) == 0) continue;
                if (StatusEffectRegistry.ById(id)?.Particle is not { } kind) continue;
                if (Random.Shared.NextSingle() >= chance) continue;
                _emitter.Puff(kind, at, 1, size);
            }
        }
    }

    /// <summary>
    /// Sheds the purple miasma of every corpse bloom whose cloud hangs (<see cref="CorpseBloom.CloudStrength"/>, the
    /// server's mirror on a client) within <see cref="ParticleConfig.FireParticleRadius"/> of the eye: puffs across
    /// the cloud's reach at <see cref="ParticleConfig.MiasmaPerSecond"/> times its strength, so the cloud is thick at
    /// the burst and thins to nothing as it fades. Cosmetic: singleplayer and a client, never a headless server.
    /// </summary>
    internal void UpdateBloomClouds(float deltaTime)
    {
        if (_serverMode || deltaTime <= 0f)
            return;
        var eye = Camera.RenderEye;
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        // A venom spitter's puddle breathes the same miasma, low over its disc
        foreach (var (center, left, _) in _world.VenomPuddles)
        {
            if (Vector3.DistanceSquared(center, eye) > reach) continue;
            var owed = ParticleConfig.MiasmaPerSecond * 0.5f * MathUtils.Clamp01(left / WildlifeConfig.SpitterPuddleSeconds) * deltaTime;
            var puffs = (int)owed + (Random.Shared.NextSingle() < owed - (int)owed ? 1 : 0);
            for (var n = 0; n < puffs; n++)
            {
                var angle = Random.Shared.NextSingle() * MathF.Tau;
                var distance = WildlifeConfig.SpitterPuddleRadius * MathF.Sqrt(Random.Shared.NextSingle());
                _fire.Puff(center + new Vector3(MathF.Cos(angle) * distance, 0.1f, MathF.Sin(angle) * distance), 1, 0f,
                    FireParticleKind.Miasma);
            }
        }
        const float radius = WildlifeConfig.BloomBurstRadiusBlocks;
        for (var i = 0; i < _mobs.Count; i++)
        {
            if (_mobs[i] is not CorpseBloom { CloudActive: true } bloom) continue;
            if (Vector3.DistanceSquared(bloom.Position, eye) > reach) continue;

            // A whole puff per whole count owed, and the fraction as a chance, so the rate holds at any frame rate
            var owed = ParticleConfig.MiasmaPerSecond * bloom.CloudStrength * deltaTime;
            var count = (int)owed;
            if (Random.Shared.NextSingle() < owed - count) count++;
            count = Math.Min(count, ParticleConfig.MiasmaMaxPerFrame);
            for (var n = 0; n < count; n++)
            {
                // Uniform over the cloud's disc, anywhere up its height
                var angle = Random.Shared.NextSingle() * MathF.Tau;
                var distance = radius * MathF.Sqrt(Random.Shared.NextSingle());
                var point = bloom.Feet + new Vector3(MathF.Cos(angle) * distance,
                    Random.Shared.NextSingle() * WildlifeConfig.BloomBurstHeightBlocks, MathF.Sin(angle) * distance);
                _fire.Puff(point, 1, 0f, FireParticleKind.Miasma);
            }
        }
    }

    // The cave motes owed but not yet spawned (UpdateCaveMotes), so the rate holds at any frame rate
    private float _caveMoteDebt;

    /// <summary>
    /// The drifting motes of the cave biome at the eye (CB-3, <see cref="CaveClimate.Motes"/>: embers in the
    /// magma deep, drifting splinters of light in a crystal cave, spores in a fungal one, steam glints in a frozen echo, dust in a desert one):
    /// at the biome's rate, owed across frames so the rate is independent of the frame rate and capped at
    /// <see cref="ParticleConfig.CaveMoteMaxPerFrame"/>, each at a random open cell within
    /// <see cref="ParticleConfig.CaveMoteRadius"/> of the eye (a point inside a solid block is tried again up to
    /// <see cref="ParticleConfig.CaveMoteSpawnTries"/> times), puffed on the campfire particle instance.
    /// Cosmetic: singleplayer, and a client from its mirrored cave biome, never a headless server.
    /// </summary>
    internal void UpdateCaveMotes(float deltaTime, CaveBiome biome)
    {
        if (_serverMode || deltaTime <= 0f)
            return;
        var (kind, rate) = CaveClimate.Motes(biome);
        EmitMotes(deltaTime, kind, rate, ref _caveMoteDebt, openAirOnly: false);
    }

    // The surface motes' share of frame time owed (UpdateSurfaceMotes)
    private float _surfaceMoteDebt;

    /// <summary>
    /// The drifting motes of the surface biome under the eye (<see cref="SurfaceClimate.Motes"/>: pollen, dust, ash),
    /// on the same emitter as the cave motes but only at points in the open air over their column's terrain, so
    /// nothing drifts through a cave or a room under the ground. None while the eye is in a cave biome (its own motes
    /// are the cave's). Cosmetic: singleplayer, and a client from its mirrored surface biome, never a headless server.
    /// </summary>
    internal void UpdateSurfaceMotes(float deltaTime, Biome biome, CaveBiome caveBiome, bool day)
    {
        if (_serverMode || deltaTime <= 0f)
            return;
        var (kind, rate) = caveBiome == CaveBiome.Plain ? SurfaceClimate.Motes(biome, day) : (null, 0f);
        EmitMotes(deltaTime, kind, rate, ref _surfaceMoteDebt, openAirOnly: true);
    }

    // Puffs the motes owed at `rate` a second, each at a random open cell within
    // CaveMoteRadius of the eye (in the open air over its column when asked); the debt carries what is not yet owed
    private void EmitMotes(float deltaTime, ParticleLook? kind, float rate, ref float debt, bool openAirOnly)
    {
        if (kind is not { } moteKind)
        {
            debt = 0f;
            return;
        }

        debt += deltaTime * rate;
        var owed = (int)debt;
        if (owed <= 0)
            return;
        debt -= owed;
        owed = Math.Min(owed, ParticleConfig.CaveMoteMaxPerFrame);

        var eye = Camera.RenderEye;
        const float radius = ParticleConfig.CaveMoteRadius;
        for (var m = 0; m < owed; m++)
        {
            for (var attempt = 0; attempt < ParticleConfig.CaveMoteSpawnTries; attempt++)
            {
                var offset = new Vector3(Random.Shared.NextSingle() * 2f - 1f, Random.Shared.NextSingle() * 2f - 1f,
                    Random.Shared.NextSingle() * 2f - 1f) * radius;
                if (offset.LengthSquared() > radius * radius) continue;
                var point = eye + offset;
                var (px, py, pz) = ((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y), (int)MathF.Floor(point.Z));
                var block = _chunkManager.GetBlockGlobal(px, py, pz);
                if (BlockType.IsSolid(block)) continue;
                if (openAirOnly && !InOpenAir(px, py, pz)) continue;
                _emitter.Puff(moteKind, point, 1, ParticleConfig.CaveMoteSpread);
                break;
            }
        }
    }

    // Whether cell (x, y, z) stands over its column's stored terrain (a client's streamed one too); unknown is not
    private bool InOpenAir(int x, int y, int z)
    {
        if (!_chunkManager.ColumnSource.TryGet(x >> Chunk.SizeShift, z >> Chunk.SizeShift, out var column) || column.IsEmpty)
            return false;
        return y > column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    /// <summary>The ground the bosses' blows heave (<see cref="UpdateBossEffects"/>), drawn by the entity pass.</summary>
    internal GroundHeave Heave { get; } = new();

    /// <summary>
    /// The bosses' shows: the Magma Elemental's fight (<see cref="VolcanoBossEffects"/>), the garden bosses'
    /// (<see cref="GardenBossEffects"/>), a pharaoh's (<see cref="PharaohEffects"/>), the forest ents' (<see cref="EntEffects"/>) and the Skeleton
    /// King's, the altar ritual's (<see cref="AltarRitualEffects"/>) and each slam's, whose club,
    /// landed within <see cref="JuiceConfig.SlamHeaveEffectRangeBlocks"/> of the eye on the authoritative world or a
    /// client's mirror (<see cref="SkeletonKing.TryTakeSlamLanded"/>), heaves the ground round the strike
    /// (<see cref="GroundHeave"/>) and jolts the camera by its distance. Cosmetic: singleplayer and a client, never a
    /// headless server.
    /// </summary>
    internal void UpdateBossEffects(float deltaTime)
    {
        if (_serverMode || deltaTime <= 0f)
            return;
        _ritual?.Update(deltaTime);

        var eye = Camera.RenderEye;
        LavaStirs.Begin();
        _volcano?.Update(eye, deltaTime);
        _frost?.Update(eye);
        _trexes?.Update(deltaTime, eye);
        _bears?.Update(eye);
        _raptors?.Update(deltaTime, _world.SkyMobs, eye);
        _gardenBosses?.Update(eye, deltaTime);
        _pharaohs?.Update(eye, deltaTime);
        _ents?.Update(eye, deltaTime);
        _gardenMobs?.Update(eye);
        LavaStirs.Update(deltaTime);
        var kings = _world.SkeletonKings;
        for (var i = 0; i < kings.Count; i++)
        {
            KingHazardLooks(kings[i], eye, deltaTime);
            if (!kings[i].TryTakeSlamLanded(out var strike)) continue;
            var distance = Vector3.Distance(strike, eye);
            if (distance > JuiceConfig.SlamHeaveEffectRangeBlocks) continue;
            Heave.Raise(_chunkManager, strike);
            Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.SlamShakeStrength, JuiceConfig.SlamShakeNearBlocks,
                JuiceConfig.SlamShakeRangeBlocks, distance));
        }
        Heave.Update(deltaTime);
    }

    // The king's other shows (PR-9): a winding-up attack's ground (SkeletonKing.Telegraph) shivers
    // until the blow lands, under its ground marks (KingGroundMarks, drawn by the world renderer); an eruption's burst
    // throws the ground there up (GroundHeave.Spike), bone-white chips and a small jolt; a warded king glows with
    // bone-white chips. Cosmetic, the king's own hazard lists on the authoritative world and on a mirror.
    private void KingHazardLooks(SkeletonKing king, Vector3 eye, float deltaTime)
    {
        if (Vector3.Distance(king.Position, eye) > JuiceConfig.SlamHeaveEffectRangeBlocks) return;
        if (king.TryTakeTelegraphStarted())
            Heave.Tremble(_chunkManager, king.Telegraph, king.TelegraphLeft);
        foreach (var burst in king.NewBursts)
        {
            Heave.Spike(_chunkManager, burst);
            _debris.Spark(burst + new Vector3(0f, 0.3f, 0f), ShrapnelConfig.BurstSparkColor, 0.6f, 14, 6f, 0.14f);
            Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.EruptionShakeStrength, JuiceConfig.SlamShakeNearBlocks,
                JuiceConfig.SlamShakeRangeBlocks, Vector3.Distance(burst, eye)));
        }
        _kingChipDebt += deltaTime * JuiceConfig.KingChipsPerSecond;
        var chips = (int)_kingChipDebt;
        _kingChipDebt -= chips;
        if (chips <= 0) return;
        if (king.Warded)
            _debris.Spark(king.Position, ShrapnelConfig.BurstSparkColor, king.BodyHalfExtent, chips, 1f, 0.06f);
    }

    private float _kingChipDebt;

    /// <summary>Shakes the local camera for a TNT blast at <paramref name="center"/>, by its distance
    /// (<see cref="ShakeFalloff"/>). Cosmetic: singleplayer and a client.</summary>
    internal void ShakeForBlast(Vector3 center) =>
        Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.BlastShakeStrength, TntManager.BlastRadius,
            JuiceConfig.BlastShakeRangeBlocks, Vector3.Distance(Camera.Position, center)));

    /// <summary>The live water ripples every splash crossing starts (<see cref="UpdateSplashes"/>), shaded
    /// by the water itself (<see cref="RippleField"/>).</summary>
    internal RippleSystem Ripples { get; } = new();

    /// <summary>What stirs the lava right now (the Magma Elemental, <see cref="VolcanoBossEffects"/>), shaded by the
    /// lava itself (<see cref="LavaStirField"/>).</summary>
    internal LavaStirSystem LavaStirs { get; } = new();

    // The sounds and clods of bodies in quicksand and deep mud; null on a headless server
    private readonly MireEffects? _mires;
    private readonly MireBubbles? _mireBubbles;

    // The local player's water-splash memory (its swim state, Camera.IsInWater)
    private readonly WaterSplashTracker _playerSplash = new();

    private readonly RainRipples _rainRipples = new();

    /// <summary>The rain landing on open water around the eye dimples it (<see cref="RainRipples"/>), by the eye's local
    /// rain (0..1). Cosmetic: never on a server.</summary>
    internal void UpdateRainRipples(float deltaTime, float rain)
    {
        if (!_serverMode) _rainRipples.Update(deltaTime, rain, Camera.RenderEye, _chunkManager, Ripples);
    }

    /// <summary>
    /// Every body that crossed a water surface this frame throws droplets off it
    /// (<see cref="WaterSplash.Track"/>): the local player by its swim state, and the mobs, drops,
    /// projectiles, falling cubes and primed TNT by their lowest point. A client's mobs and TNT are
    /// mirrors that keep their trackers across snapshots and splash from the snapshot positions; its
    /// drops and falling cubes are rebuilt each snapshot, so they never do. The same walk over the mobs advances
    /// what only the eye sees of each (<see cref="Mob.AnimateCosmetics"/>). Cosmetic: never on a server.
    /// </summary>
    internal void UpdateSplashes(float deltaTime)
    {
        if (_serverMode)
            return;
        Ripples.Update(deltaTime);
        _mires?.Update(Camera, _world.RemotePlayers, _mobs);
        _mireBubbles?.Update(deltaTime, Camera.RenderEye);
        var feet = Camera.Position - new Vector3(0f, Camera.EyeHeight, 0f);
        SoundSplash(WaterSplash.Track(_playerSplash, feet, deltaTime, 1f,
            _chunkManager, _debris, inWater: Camera.IsInWater, ripples: Ripples), feet, 1f, _playerSplash.InWater);
        foreach (var mob in _mobs)
        {
            var scale = mob.BodyHalfExtent / PlayerPhysics.PlayerRadius;
            SoundSplash(WaterSplash.Track(mob.Splash, mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f), deltaTime,
                scale, _chunkManager, _debris, ripples: Ripples), mob.Position, scale, mob.Splash.InWater);
            mob.AnimateCosmetics(deltaTime, _chunkManager);
        }
        // Index loops over the read-only lists, so a frame allocates no enumerator
        var drops = _dropManager.Drops;
        foreach (var itemDrop in drops)
            if (!itemDrop.IsAttracted)
                SoundSplash(WaterSplash.Track(itemDrop.Splash, itemDrop.Position - new Vector3(0f, ItemDrop.Size * 0.5f, 0f),
                        deltaTime, JuiceConfig.WaterSplashSmallScale, _chunkManager, _debris, ripples: Ripples),
                    itemDrop.Position, JuiceConfig.WaterSplashSmallScale, itemDrop.Splash.InWater);

        foreach (var t in _projectiles)
            SoundSplash(WaterSplash.Track(t.Splash, t.Position, deltaTime,
                JuiceConfig.WaterSplashSmallScale, _chunkManager, _debris, ripples: Ripples), t.Position,
                JuiceConfig.WaterSplashSmallScale, t.Splash.InWater);

        var falling = _falling.Falling;
        foreach (var fallingBlock in falling)
            SoundSplash(WaterSplash.Track(fallingBlock.Splash, fallingBlock.Position - new Vector3(0f, FallingBlock.HalfExtent, 0f),
                    deltaTime, JuiceConfig.WaterSplashCubeScale, _chunkManager, _debris, ripples: Ripples),
                fallingBlock.Position, JuiceConfig.WaterSplashCubeScale, fallingBlock.Splash.InWater);

        var primed = _tntManager.Primed;
        foreach (var primedTnt in primed)
            SoundSplash(WaterSplash.Track(primedTnt.Splash, primedTnt.Position - new Vector3(0f, VoxelEngine.Entities.PrimedTnt.HalfExtent, 0f),
                    deltaTime, JuiceConfig.WaterSplashCubeScale, _chunkManager, _debris, ripples: Ripples),
                primedTnt.Position, JuiceConfig.WaterSplashCubeScale, primedTnt.Splash.InWater);
    }

    // A crossing hard enough to throw droplets is heard: a splash for a body going in, water streaming off one coming
    // out, a plop for something small either way. Like the droplets, each side makes its own from the bodies it sees
    private void SoundSplash(int droplets, Vector3 at, float scale, bool entered)
    {
        if (droplets > 0)
            _world.Sounds.PlayAt(SfxLibrary.SplashGroupFor(scale, entered), at);
    }

    /// <summary>The trails and end bursts of the projectiles that leave any (<see cref="ProjectileTrails"/>: a fire
    /// wisp's firebolt; <see cref="ChargedShotTrails"/>: a bow's shot), the local ones and a client's mirrored
    /// ones alike, and the insects that stream after some (<see cref="SwarmFlock"/>). Cosmetic: never on a
    /// server.</summary>
    internal void UpdateProjectileTrails(float deltaTime)
    {
        if (_serverMode) return;
        _trails.Update(deltaTime, _projectiles, Camera.RenderEye);
        _shots.Update(_projectiles, Camera.RenderEye);
        _swarms?.Update(deltaTime, Camera.RenderEye);
    }

    /// <summary>
    /// The local player's bubbles: the steady exhale while the eye is under, plus a burst from the
    /// head on each swim stroke (not in lava), and the water column's own life around the eye
    /// (<see cref="UnderwaterAmbience"/>: marine snow and vent streams). Cosmetic, so singleplayer and a client run it and a
    /// server, whose hovering camera is nobody, does not.
    /// </summary>
    internal void UpdateBubbles(float deltaTime)
    {
        if (_serverMode)
            return;
        _bubbles.TrackSwimStrokes(Camera.SwimStrokeCount, Camera.Position,
            Vector3Utils.FromYawPitch(Camera.PlayerYaw, 0f), Camera.IsEyeInWater && !Camera.IsEyeInMurk);
        _underwater.Update(deltaTime, Camera.RenderEye, Camera.IsEyeInWater && !Camera.IsEyeInMurk,
            Camera.EyeOpenWater, _chunkManager, _bubbles);
        _bubbles.Update(deltaTime, Camera.RenderEye, Camera.ViewDirection, Camera.IsEyeInWater, _chunkManager);
    }

    /// <summary>
    /// Fills <see cref="_lavaVents"/> with the world cells of the exposed hot-fluid vents
    /// (<see cref="Chunk.HotFluidVents"/>) within <see cref="ParticleConfig.LavaVentRadius"/>
    /// of <paramref name="eye"/>, at most <see cref="ParticleConfig.LavaVentMaxEmitters"/>
    /// of them. Chunks are walked nearest-first so a hard cap is spent on the pool beside the
    /// player, and when a lake offers more vents than the cap the set is thinned by a stable
    /// per-cell hash rather than truncated: truncating hands every emitter to the one chunk
    /// nearest the eye, which may lie entirely behind the camera.
    /// </summary>
    internal void GatherLavaVents(Vector3 eye)
    {
        using var _ = TraceRecorder.Zone("fires.lavaVents");
        _lavaVents.Clear();
        _lavaVentChunks.Clear();
        const float radius = ParticleConfig.LavaVentRadius;
        const float chunkReach = radius + Chunk.Size;
        const float half = Chunk.Size * 0.5f;
        foreach (var chunk in _chunkManager.EmitterChunks)
        {
            if (chunk.HotFluidVents is null) continue;
            var d2 = Vector3.DistanceSquared(chunk.Position * Chunk.Size + new Vector3(half), eye);
            if (d2 > chunkReach * chunkReach) continue;
            _lavaVentChunks.Add((d2, chunk));
        }
        if (_lavaVentChunks.Count == 0) return;
        _lavaVentChunks.Sort(NearestVentChunkFirst);

        // Pass 1 counts the candidates, so pass 2 can keep each with probability cap / count
        var candidates = 0;
        foreach (var (_, chunk) in _lavaVentChunks)
        {
            var origin = chunk.Position * Chunk.Size;
            candidates += chunk.HotFluidVents!.Count(idx => Vector3.DistanceSquared(origin + Chunk.LocalOfIdx(idx), eye) <= radius * radius);
        }
        if (candidates == 0) return;
        var keep = MathF.Min(1f, ParticleConfig.LavaVentMaxEmitters / (float)candidates);
        foreach (var (_, chunk) in _lavaVentChunks)
        {
            var origin = chunk.Position * Chunk.Size;
            foreach (var idx in chunk.HotFluidVents!)
            {
                var cell = origin + Chunk.LocalOfIdx(idx);
                if (Vector3.DistanceSquared(cell, eye) > radius * radius) continue;
                if (keep < 1f && VentHash01(cell) >= keep) continue;
                _lavaVents.Add(cell);
                if (_lavaVents.Count >= ParticleConfig.LavaVentMaxEmitters) return;
            }
        }
    }

    /// <summary>
    /// The hot-spring steam: gathers every spring water top (<see cref="Chunk.SpringVents"/>) within
    /// <see cref="ParticleConfig.SpringSteamRadius"/> of the eye, nearest chunks first and at
    /// most <see cref="ParticleConfig.SpringSteamMaxVents"/> of them, and puffs a pale
    /// <see cref="FireParticleKind.Steam"/> wisp over each at
    /// <see cref="ParticleConfig.SpringSteamPerSecond"/> per vent (the campfire instance's
    /// <see cref="FireParticleSystem.Puff"/>, like the hardening-lava steam). Cosmetic: a headless
    /// server never runs it.
    /// </summary>
    internal void UpdateSpringSteam(float deltaTime, Vector3 eye)
    {
        _springVents.Clear();
        _springVentChunks.Clear();
        const float radius = ParticleConfig.SpringSteamRadius;
        const float chunkReach = radius + Chunk.Size;
        const float half = Chunk.Size * 0.5f;
        foreach (var chunk in _chunkManager.EmitterChunks)
        {
            if (chunk.SpringVents is null) continue;
            var d2 = Vector3.DistanceSquared(chunk.Position * Chunk.Size + new Vector3(half), eye);
            if (d2 > chunkReach * chunkReach) continue;
            _springVentChunks.Add((d2, chunk));
        }
        if (_springVentChunks.Count == 0)
        {
            _springSteamDebt = 0f;
            return;
        }

        _springVentChunks.Sort(NearestVentChunkFirst);
        foreach (var (_, chunk) in _springVentChunks)
        {
            var origin = chunk.Position * Chunk.Size;
            foreach (var idx in chunk.SpringVents!)
            {
                var cell = origin + Chunk.LocalOfIdx(idx);
                if (Vector3.DistanceSquared(cell, eye) > radius * radius) continue;
                _springVents.Add(cell);
                if (_springVents.Count >= ParticleConfig.SpringSteamMaxVents) break;
            }
            if (_springVents.Count >= ParticleConfig.SpringSteamMaxVents) break;
        }

        _springSteamDebt += deltaTime * ParticleConfig.SpringSteamPerSecond * _springVents.Count;
        var puffs = (int)_springSteamDebt;
        if (puffs <= 0) return;
        _springSteamDebt -= puffs;
        puffs = Math.Min(puffs, ParticleConfig.SpringSteamMaxPuffsPerFrame);
        for (var i = 0; i < puffs; i++)
        {
            var vent = _springVents[Random.Shared.Next(_springVents.Count)];
            _fire.Puff(vent + new Vector3(0f, 1f, 0f), ParticleConfig.SpringSteamCount,
                ParticleConfig.SpringSteamSpread, FireParticleKind.Steam);
        }
    }

    /// <summary>
    /// The torch flames: gathers every flame point (<see cref="Chunk.FlamePoints"/>) within
    /// <see cref="ParticleConfig.TorchFlameRadius"/> of the eye, nearest chunks first and at most
    /// <see cref="ParticleConfig.TorchFlameMaxEmitters"/> of them, and burns them in the torch
    /// particle instance, drifting with <paramref name="wind"/>. No point lights: a torch's own block
    /// light already lights it. Cosmetic: a headless server never runs it.
    /// </summary>
    internal void UpdateTorchFlames(float deltaTime, Vector2 wind)
    {
        using var _ = TraceRecorder.Zone("fires.torches");
        if (_serverMode)
            return;
        var eye = Camera.RenderEye;
        _torchFlames.Clear();
        _torchFlameChunks.Clear();
        const float radius = ParticleConfig.TorchFlameRadius;
        const float chunkReach = radius + Chunk.Size;
        const float half = Chunk.Size * 0.5f;
        foreach (var chunk in _chunkManager.EmitterChunks)
        {
            if (chunk.FlamePoints is null) continue;
            var d2 = Vector3.DistanceSquared(chunk.Position * Chunk.Size + new Vector3(half), eye);
            if (d2 <= chunkReach * chunkReach)
                _torchFlameChunks.Add((d2, chunk));
        }

        if (_torchFlameChunks.Count > 1)
            _torchFlameChunks.Sort(NearestVentChunkFirst);
        foreach (var (_, chunk) in _torchFlameChunks)
        {
            var origin = chunk.Position * Chunk.Size;
            foreach (var local in chunk.FlamePoints!)
            {
                var point = origin + local;
                if (Vector3.DistanceSquared(point, eye) > radius * radius) continue;
                _torchFlames.Add(point);
                if (_torchFlames.Count >= ParticleConfig.TorchFlameMaxEmitters) break;
            }
            if (_torchFlames.Count >= ParticleConfig.TorchFlameMaxEmitters) break;
        }

        _torchFlames.AddRange(_goblinTorches);
        _torchFire.Update(deltaTime, _torchFlames, eye, wind: wind);
    }

    /// <summary>A stable 0..1 hash of a cell, so the thinned vent set does not flicker frame to frame.</summary>
    private static float VentHash01(Vector3 cell)
    {
        var h = (uint)(int)cell.X * 73856093u ^ (uint)(int)cell.Y * 19349663u ^ (uint)(int)cell.Z * 83492791u;
        h ^= h >> 13;
        h *= 0x5bd1e995u;
        h ^= h >> 15;
        return (h & 0xFFFFFF) / 16777216f;
    }
}
