using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Windowing;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Wheels;
using VoxelEngine.Items;
using VoxelEngine.Lod;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Map;
using VoxelEngine.Networking.Client;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Telegraphs;
using VoxelEngine.Saves;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Populations;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.UI.Building;
using VoxelEngine.UI.Hud.Passing;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Circle;
using VoxelEngine.Player.Grapple;
using VoxelEngine.UI.Fishing;
using VoxelEngine.UI.Forge;
using VoxelEngine.UI.OrbTable;
using VoxelEngine.UI.SideConfig;
using VoxelEngine.UI.StationTools;
using VoxelEngine.UI.ChestFilter;
using VoxelEngine.UI.CompassPanel;
using VoxelEngine.UI.Sign;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Waystone;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.Rendering;

/// <summary>
/// The world's draw: every render pass of a frame in order (shadows, reflection, far LOD, chunks,
/// entities, contact AO, the selection overlay, water, clouds, particles, rays, godrays and the post
/// pass) and the HUD over it. Owned by <see cref="World"/>, which hands it every list and system it
/// draws; Program calls <see cref="Render"/> and <see cref="RenderUI"/> from its render callback, on
/// the main thread only.
/// </summary>
internal sealed class WorldRenderer
{
    private readonly World _world;
    private readonly IWindow? _window;
    private readonly ChunkManager _chunkManager;
    private readonly LodManager _lodManager;
    private readonly DropManager _dropManager;
    private readonly ExplosionManager _explosions;
    private readonly FallingBlockManager _falling;
    private readonly GoblinManager? _goblins;
    private readonly CampfireManager _campfires;
    private readonly QuernManager _querns;
    private readonly KilnManager _kilns;
    private readonly CastingManager _casting;
    private readonly List<TopplingTree> _toppling;
    // The clip-animated kinds' lists, refilled each frame for the water mirror
    private readonly List<IReadOnlyList<RiggedMob>> _riggedKinds = new(6);
    private readonly List<ThrownProjectile> _projectiles;
    private readonly List<RemotePlayer> _remotePlayers;
    private readonly BlockDebrisSystem _debris;
    private readonly LeafParticleSystem _leaves;
    private readonly FireParticleSystem _fire;
    private readonly FireParticleSystem _lavaFire;
    private readonly FireParticleSystem _torchFire;
    private readonly BubbleParticleSystem _bubbles;
    private readonly SliceTrailSystem _sliceTrails;
    // This frame's boss ground marks, refilled every frame
    private readonly List<GroundMark> _groundMarks = [];
    private readonly List<BookHolder> _bookHolders = [];
    private readonly PlayerHealth _health;
    private readonly HotbarNameFade _hotbarName;
    private readonly HotbarPickupPop _hotbarPops;
    private readonly StaffSlotIndicator _staffSlot = new();
    private readonly MapPins _mapPins = new();
    // The local player's marks of each kind of place, as the map pins read them (one delegate, not one a frame)
    private System.Func<MapPlace, PlaceMarks>? _marksOf;
    // The mining and placement pop's geometry, rebuilt each frame a pop is drawn
    private readonly BlockPopGeometry _pop = new();
    // Built on the first HUD frame, so a server's world (which never draws one) scans nothing
    private MapTracker? _mapTracker;

    /// <summary>The world's map, once the first HUD frame built it (<see cref="EnsureMap"/>; never on a server, which
    /// draws none): what <c>WorldPersistence</c> saves.</summary>
    internal MapTracker? Map => _mapTracker;
    private double _mapTime = double.NaN;

    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private Inventory Inventory => _world.Inventory;

    // The armor look is rebuilt only when the worn set changes
    private int _armorVersion;
    private bool _armorSeen;
    private HudToast Toast => _world.Hud.Toast;
    private IReadOnlyList<Slime> Slimes => _world.Populations.Slimes;
    private IReadOnlyList<Goblin> Goblins => _world.Populations.Goblins;
    private PowerPartScene PartScene => new(_chunkManager.PartChunks, _world.Stations.Power, _world.Stations.Machines.Motion, _world.Stations.Querns);

    // Everyone holding the open Codex Arcana in view: the local player, then the remote ones
    private (ushort Id, byte State) BlockAt(int x, int y, int z) =>
        _chunkManager.TryGetCell(x, y, z, out var id, out var state) ? (id, state) : (BlockType.Air, (byte)0);

    private List<BookHolder> BookHolders()
    {
        _bookHolders.Clear();
        if (Player.Book.Held > 0.01f && (LocalPlayer.HasHeld || LocalPlayer.HasOffhand) && !Player.HidesHeld)
            _bookHolders.Add(new BookHolder(Player, Camera.Position, Camera.PlayerYaw, Camera.Pitch));
        foreach (var remote in _remotePlayers)
            if (remote.Model.Book.Holding && !remote.IsDead && !remote.Model.HidesHeld)
                _bookHolders.Add(new BookHolder(remote.Model, remote.Eye, remote.Yaw, remote.Pitch));
        return _bookHolders;
    }

    // Every grappling hook that is out, each with the left fist its rope is tied to (ReachPose reaches it along it):
    // the local player's, then the remote ones'
    private List<GrapplePass.DrawnHook> GrappleHooks()
    {
        _grappleHooks.Clear();
        var look = GrappleLook.Of(Camera.Grapple);
        if (look.IsOut)
        {
            var back = Player.FirstPersonBack * (1f - Camera.ShoulderBlend);
            _grappleHooks.Add(new(Player.GetOffhandAnchorMatrix(Camera.Position, Camera.PlayerYaw, back, Camera.Pitch).Translation,
                look, Camera.Grapple.Thrown));
        }
        foreach (var remote in _remotePlayers)
            if (remote.Grapple.IsOut)
                _grappleHooks.Add(new(remote.Model.GetOffhandAnchorMatrix(remote.Eye, remote.Yaw, 0f, remote.Pitch).Translation,
                    remote.Grapple, remote.Hook));
        return _grappleHooks;
    }

    private readonly List<GrapplePass.DrawnHook> _grappleHooks = [];

    // Every glider held open overhead (or folding away): the local player's, then the remote ones'
    private List<GliderPass.DrawnGlider> OpenGliders()
    {
        _gliders.Clear();
        if (Player.Glide.IsShown && Camera.Glide.Profile is { } own)
            _gliders.Add(new(Player.GetGliderMatrix(Camera.Position, Camera.PlayerYaw,
                Player.FirstPersonBack * (1f - Camera.ShoulderBlend), Camera.Pitch), Camera.Position, own));
        foreach (var remote in _remotePlayers)
            if (remote.Model.Glide.IsShown && remote.Glider is { } theirs)
                _gliders.Add(new(remote.Model.GetGliderMatrix(remote.Eye, remote.Yaw, 0f, remote.Pitch), remote.Eye, theirs));
        return _gliders;
    }

    private readonly List<GliderPass.DrawnGlider> _gliders = [];

    // Every clip-animated kind's list, for the entity pass and the water mirror alike
    private List<IReadOnlyList<RiggedMob>> RiggedKinds()
    {
        _riggedKinds.Clear();
        _riggedKinds.Add(_world.Populations.HellMobs);
        _riggedKinds.Add(_world.Populations.SkyMobs);
        _riggedKinds.Add(_world.Populations.Wildlife);
        _riggedKinds.Add(_world.Populations.Skeletons);
        _riggedKinds.Add(_world.Populations.SkeletonKings);
        _riggedKinds.Add(_world.Populations.CaveMobs);
        _riggedKinds.Add(_world.Populations.GardenBosses);
        _riggedKinds.Add(_world.Populations.ForestEnts);
        _riggedKinds.Add(_world.Populations.GardenMobs.Mobs);
        _riggedKinds.Add(_world.Dummies.All);
        return _riggedKinds;
    }
    private IReadOnlyList<Mob> Mobs => _world.Mobs;
    private DamageNumberPool DamageNumbers => _world.Hud.DamageNumbers;
    private double Now => _world.Clock.Now;
    private double LightingTime => _world.Clock.LightingTime;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;
    private LeftClickAction LeftClick => _world.LeftClick;
    private BlockPlacer Placer => _world.Placer;
    private BlockEditor Edits => _world.Edits;

    internal WorldRenderer(World world, IWindow? window, ChunkManager chunkManager, LodManager lodManager,
        DropManager dropManager, ExplosionManager explosions, FallingBlockManager falling, MobPopulations populations,
        WorldStations stations, List<TopplingTree> toppling, List<ThrownProjectile> projectiles,
        List<RemotePlayer> remotePlayers, WorldParticles particles, PlayerHealth health, HudState hud)
    {
        _world = world;
        _window = window;
        _chunkManager = chunkManager;
        _lodManager = lodManager;
        _dropManager = dropManager;
        _explosions = explosions;
        _falling = falling;
        _goblins = populations.GoblinManager;
        _campfires = stations.Campfires;
        _querns = stations.Querns;
        _kilns = stations.Kilns;
        _casting = stations.Casting;
        _toppling = toppling;
        _projectiles = projectiles;
        _remotePlayers = remotePlayers;
        _debris = particles.Debris;
        _leaves = particles.Leaves;
        _fire = particles.Fire;
        _lavaFire = particles.LavaFire;
        _torchFire = particles.TorchFire;
        _bubbles = particles.Bubbles;
        _sliceTrails = particles.SliceTrails;
        _health = health;
        _hotbarName = hud.HotbarName;
        _hotbarPops = hud.HotbarPops;
    }

    // Now at the last AdvanceChunkFades
    private double _lastFadeTime;

    // The first frame has no previous stamp, so it falls back to one 60 Hz step. The clamp keeps a hitch (or a debugger
    // break) from advancing every streaming chunk straight to full alpha.
    private void AdvanceChunkFades()
    {
        var seconds = _lastFadeTime > 0 ? MathUtils.Clamp(Now - _lastFadeTime, 0.0, 0.1) : 1.0 / 60.0;
        _lastFadeTime = Now;
        _chunkManager.AdvanceFades(seconds);
    }

    internal void Render(RenderManager renderManager)
    {
        // The cave cull first: the passes below read what it reached
        using (TraceRecorder.Zone("caves.walk"))
            _chunkManager.UpdateCaveCull(Camera.RenderEye);

        var armorVersion = Inventory.Equipment.Version;
        if (armorVersion != _armorVersion || !_armorSeen)
        {
            renderManager.Players.LocalArmor = ArmorLook.From(Inventory.Equipment);
            _armorVersion = armorVersion;
            _armorSeen = true;
        }

        // Depth-only sun pass first: every world draw below samples the shadow map it fills. It
        // times itself as the shadowNear and shadowFar rows. Skipped where the camera sees nothing sky-lit (deep in a
        // cave or the hell): the sun's shadows would fall on nothing in view
        renderManager.Rails.Scene = _world.Railway;
        renderManager.Wires.Scene = _world.Electricity.Graph;
        renderManager.Statues.Scene = (_world.Landmarks.Statues, _world.Shows?.StatueCrumbles);
        renderManager.Fossils.Scene = _world.Stations.Pedestals.Standing;
        renderManager.EntOaks.Update(_world.Populations.ForestEnts, _chunkManager);
        renderManager.Players.LocalLash = _world.Particles.Whips.Local;
        if (_chunkManager.CaveCull.SeesSky)
            renderManager.Shadows.RenderShadows(Camera, _chunkManager.CullTable, _explosions.Primed, _falling.Drawn, _toppling, Player, Slimes,
                _lodManager.RegionList, goblins: Goblins, hellMobs: _world.Populations.HellMobs,
                skyMobs: _world.Populations.SkyMobs, sandworms: _world.Populations.Sandworms, skeletons: _world.Populations.Skeletons,
                skeletonKings: _world.Populations.SkeletonKings, caveMobs: _world.Populations.CaveMobs, gardenBosses: _world.Populations.GardenBosses, forestEnts: _world.Populations.ForestEnts,
                gardenMobs: _world.Populations.GardenMobs.Mobs, wildlife: _world.Populations.Wildlife, dummies: _world.Dummies.All,
                chestChunks: _chunkManager.ChestChunks, chestLids: _world.Openables.ChestLids,
                doorSwings: _world.Openables.DoorSwings.Active, bellSwings: _world.Openables.BellSwings.Active, parts: PartScene);

        FrameProfiler.Begin(ProfileSection.Reflection);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.Reflection);
        // One frustum pass over the translucent draws feeds both this and the water pass, and
        // tells the reflection whether there is any water on screen to be worth rendering
        renderManager.Terrain.CullWater(Camera, _chunkManager.TranslucentRenderable, _lodManager.RegionList,
            _chunkManager.CaveCull);
        renderManager.Reflection.RenderReflection(Camera, _chunkManager.CullTable, _lodManager.RegionList,
            new ReflectionEntities(_dropManager.Drops, _projectiles, _explosions, _falling.Drawn, Slimes, Goblins,
                _toppling, Player, RiggedKinds()));
        renderManager.GpuTimer.EndGpuPass(ProfileSection.Reflection);
        FrameProfiler.End(ProfileSection.Reflection);

        // From here the world program also writes the glow buffer the bloom blurs; it is switched off
        // around every pass whose shader has no glow output (see RenderTargets.SetGlowWrites)
        AdvanceChunkFades();
        if (_chunkManager.AnyFading)
        {
            // A fading chunk blends with what lies behind it, so back to front
            RenderSky(renderManager);
            SetGlow(renderManager, true);
            RenderLod(renderManager);
            RenderChunks(renderManager);
        }
        else
        {
            // Front to back, so the depth test drops the far terrain and the sky that is hidden anyway. A region still
            // fading in blends with the sky, which goes before the far terrain then
            var skyFirst = _lodManager.AnyFading;
            SetGlow(renderManager, true);
            RenderChunks(renderManager);
            if (!skyFirst) RenderLod(renderManager);
            SetGlow(renderManager, false);
            RenderSky(renderManager);
            SetGlow(renderManager, true);
            if (skyFirst) RenderLod(renderManager);
        }

        // The frustum test inside RenderWorld has just counted what is on screen
        FrameProfiler.SetCounts(_chunkManager.LoadedChunkCount, renderManager.Terrain.LastVisibleChunkCount,
            _lodManager.CompletedBuildCount, _lodManager.RegionList.Count);

        // Free-list instrument for item D5, in the fixed order opaque/translucent/lod. Same call
        // site and same frame position as the counts above: the pools are render-thread-only and
        // this is where they already live.
        FrameProfiler.SetGeometryCounts(
            renderManager.OpaqueChunkGeometry.FreeBlockCount,
            renderManager.TranslucentChunkGeometry.FreeBlockCount,
            renderManager.LodGeometry.FreeBlockCount,
            renderManager.OpaqueChunkGeometry.PeakFreeBlockCount,
            renderManager.TranslucentChunkGeometry.PeakFreeBlockCount,
            renderManager.LodGeometry.PeakFreeBlockCount,
            renderManager.OpaqueChunkGeometry.ScanSteps,
            renderManager.TranslucentChunkGeometry.ScanSteps,
            renderManager.LodGeometry.ScanSteps);

        FrameProfiler.Begin(ProfileSection.EntityPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.EntityPass);
        renderManager.Objects.RenderItemDrops(Camera, _dropManager.Drops);
        renderManager.Objects.RenderThrown(Camera, _projectiles);
        renderManager.Players.RenderLures(Camera, _world.Angling.Lures);
        renderManager.Objects.RenderTempWebs(Camera, _world.TempWebs.Visible);
        renderManager.Stations.CharredSticks.Render(Camera, _campfires);
        renderManager.Stations.RenderCampfireCooking(Camera, _campfires);
        renderManager.Stations.RenderQuerns(Camera, _querns);
        renderManager.Stations.PowerParts.Render(Camera, PartScene);
        renderManager.Stations.StumpLogs.Render(Camera, _world.Stations.Stumps);
        renderManager.Stations.BuildingSites.RenderSolid(Camera, _world.Stations.Sites, _world.SiteGhost, AimedCell, Inventory, BlockAt);
        renderManager.Stations.MilkJets.Render(Camera, _world.Particles.MilkStream.Jets, (float)Now);
        renderManager.Stations.RenderIngotPiles(Camera, _world.Stations.IngotPiles);
        renderManager.Stations.RenderBonePiles(Camera, _world.Landmarks.Towers);
        renderManager.Stations.RenderKilns(Camera, _kilns);
        renderManager.Stations.RenderStandingCrucibles(Camera, _world.Stations.StandingCrucibles);
        renderManager.Smithing.RenderSmithing(Camera, _world.Stations.Smithing, _chunkManager);
        renderManager.Stations.RenderCastings(Camera, _casting);
        renderManager.Stations.ArcanaWorks.Render(Camera, _world.Stations.Works, (float)Now);
        renderManager.Stations.GardenPanels.Render(Camera, _world.Landmarks.Gardens, _world.Landmarks.Puzzles, _chunkManager);
        renderManager.Chests.RenderChests(Camera, _chunkManager.ChestChunks, _world.Openables.ChestLids, _world.Openables.ChestFilter);
        renderManager.Rails.Render(Camera, _world.Railway, LeftClick.Rails.Mark, Now);
        renderManager.Wires.Render(Camera, _world.Electricity.Graph, _world.Electricity.Clicks.Ghost, Now);
        renderManager.Swarms.Render(Camera, _world.Ambient.Swarms, Now);
        renderManager.Statues.Render(Camera);
        renderManager.Fossils.Render(Camera);
        renderManager.Doors.RenderDoors(Camera, _world.Openables.DoorSwings.Active);
        renderManager.Bells.Render(Camera, _world.Openables.BellSwings.Active);
        renderManager.Garden.Render(Camera, _world.Shows?.GardenEffects);
        renderManager.Channels.Render(Camera, _world.Shows?.ChannelEffects, (float)Now);
        renderManager.SealSlab.Render(Camera, _world.Shows?.ChamberSeals);
        renderManager.Objects.RenderExplosives(Camera, _explosions);
        renderManager.Objects.RenderFallingBlocks(Camera, _falling.Drawn);
        renderManager.Mobs.RenderMobs(Camera, Slimes, Goblins, RiggedKinds(), _world.Populations.Sandworms);
        renderManager.EntOaks.Render(Camera);
        // A pour's stream takes the metal of the mold it runs into
        renderManager.Players.Casting = _world.Stations.Casting;
        renderManager.Players.RenderRemotePlayers(Camera, _remotePlayers);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.EntityPass);
        FrameProfiler.End(ProfileSection.EntityPass);

        // Contact AO reads the scene depth, so it goes after everything above (which writes
        // honest depth) and before the healthbars and first-person head (drawn without depth, so
        // terrain AO would smudge them) and every later pass. Debris, toppling trees, the player
        // and the held item simply receive none.
        FrameProfiler.Begin(ProfileSection.AoPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.AoPass);
        renderManager.Screen.RenderContactAo(Camera);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.AoPass);
        FrameProfiler.End(ProfileSection.AoPass);

        FrameProfiler.Begin(ProfileSection.EntityPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.EntityPass);
        renderManager.Objects.RenderBlockDebris(Camera, _debris.Debris);
        renderManager.Crumble.Render(Camera, _world.Particles.Crumbles.Pool.Bursts);
        if (_world.Shows?.CollapseEffects is { } collapse)
            renderManager.Objects.RenderCollapseDebris(Camera, collapse.Debris);
        renderManager.Objects.RenderGroundHeave(Camera, _world.Ambient.Heave);
        foreach (var tree in _toppling)
            renderManager.Objects.RenderTopplingTree(Camera, tree);
        renderManager.Players.LocalAnglerId = _world.Angling.LocalAnglerId;
        renderManager.Players.LocalBait = RodBait.Of(RodBait.HeldRod(Inventory)).BaitId;
        CrucibleInventory.TryHeld(Inventory, out var heldCrucible, out var heldMolten01);
        renderManager.Players.LocalCrucible = (heldCrucible.MostMoltenMaterial, heldMolten01);
        CrucibleInventory.TryOffhand(Inventory, out var offhandCrucible, out var offhandMolten01);
        renderManager.Players.LocalOffhandCrucible = (offhandCrucible.MostMoltenMaterial, offhandMolten01);
        renderManager.Players.AnglerOf ??= _world.Angling.LookOf;
        renderManager.Players.RenderPlayer(Camera, Player);
        renderManager.Players.RenderHeldItem(Camera, Player, LocalPlayer.HeldId, LocalPlayer.HasHeld,
            (float)Now, Compass.HeadingFromYaw(Camera.Yaw));
        renderManager.Players.RenderHeldItem(Camera, Player, LocalPlayer.OffhandId, LocalPlayer.HasOffhand,
            (float)Now, Compass.HeadingFromYaw(Camera.Yaw), offhand: true);
        renderManager.Players.BookPages.Render(Camera, BookHolders(), (float)Now);
        renderManager.Players.Grapples.Render(Camera, GrappleHooks());
        renderManager.Players.Gliders.Render(Camera, OpenGliders());
        renderManager.Players.Whips.Render(Camera, _world.Particles.Whips.All);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.EntityPass);
        FrameProfiler.End(ProfileSection.EntityPass);

        // The breaking overlay, the face highlight and the pops are world geometry on the targeted block, so
        // they draw with the entities and BEFORE the water pass. Drawn after it, the water's written depth would
        // cull them outright whenever the targeted block sits under the surface while the eye is above it - the
        // crack simply would not appear. Drawing them here lets the water blend and refract over them exactly as it
        // does over the block itself. The outline is only queued here and drawn after the water (see there).
        // Guarded rather than an early return, which would skip the passes below.
        SetGlow(renderManager, false);
        if (LeftClick.Rails.Mark is { } mark) renderManager.Rails.RenderCracks(Camera, mark);
        RenderWornBlocks(renderManager);
        var placePopGrow = Placer.PlacePopGrowNow;
        if (!Camera.Scene.IsViewing && (LeftClick.HasSelectedBlock || LeftClick.BridgeCell != null || placePopGrow > 0f))
        {
            FrameProfiler.Begin(ProfileSection.SelectPass);
            renderManager.GpuTimer.BeginGpuPass(ProfileSection.SelectPass);

            // Looking down past the edge the ray may hit nothing at all, and the bridge outline still shows
            if (LeftClick.BridgeCell is { } bridgeOnly && !LeftClick.HasSelectedBlock)
                renderManager.Selection.RenderBlockSelection(Camera, bridgeOnly, LeftClick.BridgeFace);
            else if (LeftClick.HasSelectedBlock)
            {
                // While mining, the outline and the break overlay ride along with the popping block
                var popGrow = LeftClick.IsBreaking ? LeftClick.BlockPopGrowNow : 0f;

                // The chunk mesh still holds the block at rest size, so the pop is only needed (and only
                // hides it) while it is grown
                if (popGrow > 0f && BlockPopGeometry.CanPop(BlockType.ById[LeftClick.BreakingBlockId], placing: false))
                    RenderPop(renderManager, LeftClick.BreakingBlockPosition, LeftClick.BreakingBlockId, popGrow);

                // A crouched aim at the edge underfoot outlines the empty cell a placement would bridge into, unless a
                // mining hit is under way on the real target
                if (LeftClick.BridgeCell is { } bridgeCell && !LeftClick.IsBreaking)
                    renderManager.Selection.RenderBlockSelection(Camera, bridgeCell, LeftClick.BridgeFace);
                // Rails in front of the block take the click, so the block behind them is not outlined
                else if (!LeftClick.Rails.IsAimed)
                {
                    var selectedId = Edits.BlockIdAt(LeftClick.SelectedBlockPosition);
                    var selectedBoxes = HitboxesAt(LeftClick.SelectedBlockPosition, selectedId);
                    var (sx, sy, sz) = LeftClick.SelectedBlockPosition.BlockCell();
                    renderManager.Selection.RenderBlockSelection(Camera, LeftClick.SelectedBlockPosition, LeftClick.SelectedFaceNormal, popGrow,
                        selectedId, LeftClick.SelectedBoxIndex, selectedBoxes,
                        WholeBlock.OutlineAt(_chunkManager, selectedId, sx, sy, sz, selectedBoxes), LeftClick.IsBreaking);
                }

                // A chopped natural trunk shows its progress as the eaten face instead of the crack overlay
                if (LeftClick.IsBreaking && !LeftClick.ShowsEatenFace)
                    renderManager.Selection.RenderBlockBreaking(Camera, LeftClick.BreakingBlockPosition, LeftClick.BreakProgress, popGrow, LeftClick.BreakingBlockId,
                        CrackBoxesAt(LeftClick.BreakingBlockPosition, LeftClick.BreakingBlockId));
            }

            // A just-placed block pops in; skipped while that same cell is the one being mined,
            // whose own out-and-back pop is already playing there, and for a block that never pops
            // (BlockPopGeometry.CanPop: a stack growing, a quern, a multiblock, a fluid just appear)
            if (placePopGrow > 0f && BlockPopGeometry.CanPop(BlockType.ById[Placer.PlacePopId], placing: true)
                && !(LeftClick.IsBreaking && LeftClick.BreakingBlockPosition == Placer.PlacePopPosition))
                RenderPop(renderManager, Placer.PlacePopPosition, Placer.PlacePopId, placePopGrow);

            renderManager.GpuTimer.EndGpuPass(ProfileSection.SelectPass);
            FrameProfiler.End(ProfileSection.SelectPass);
        }

        RenderScanGlow(renderManager);

        // The bosses' ground marks: translucent decals on the ground an attack will strike, and the frost ring of a yeti's
        // slam, drawn over the finished terrain and entities but before the water, which blends over them like over the
        // ground itself
        _groundMarks.Clear();
        BossGroundMarks.Collect(_world.Populations.SkeletonKings, _groundMarks);
        BossGroundMarks.Collect(_world.Populations.CaveMobs, _groundMarks);
        BossGroundMarks.Collect(_world.Populations.GardenBosses, _groundMarks);
        BossGroundMarks.Collect(_world.Populations.ForestEnts, _groundMarks);
        BossGroundMarks.Collect(_world.Populations.Sandworms, _groundMarks);
        SandwormGroundMarks.Collect(_world.Populations.Quicksand, _groundMarks);
        foreach (var animal in _world.Populations.Wildlife)
            if (animal is Yeti yeti) YetiShockRing.Collect(yeti, _groundMarks);
        if (_groundMarks.Count > 0)
            renderManager.GroundMarks?.Render(_groundMarks, Camera.GetViewProjection(), Camera.RenderEye, (float)Now);

        // Seen from under water the clouds lie beyond the surface, so they go first there
        RenderClouds(renderManager, beforeWater: true);

        // Water draws after the world and entities: it blends, so everything it can cover has to be
        // in the depth buffer already
        FrameProfiler.Begin(ProfileSection.WaterPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.WaterPass);
        SetGlow(renderManager, true);
        // The altar's light goes under the forcefield it strikes, which writes depth
        renderManager.Billboards.RenderTowerBeams(Camera, _world.Shows?.DomeEffects.Showing, Now);
        var channelsWait = renderManager.Channels.GatherWater(Camera, _world.Shows?.ChannelEffects);
        var splashes = _world.Ambient.StandingSplashes?.Splashes ?? [];
        var sheetsWait = renderManager.ShoreSheets.IsWaiting(Camera);
        // The outlined cells of a held book's structure draw with the selection outline, after the translucent pass
        var showGhost = _world.Ghost.Corner != null && Magic.Book.HeldBook.IsAnyInHands(_world.Inventory);
        // ...as does the outline of what a door, a workbench or a water wheel in hand would fill, when no such book shows
        // its own
        if (!showGhost && !Camera.Scene.IsViewing && (_world.SiteGhost.Recipe != null ? _world.SiteGhost.Plan : Placer.Preview()) is { } plan)
            renderManager.Selection.QueuePreview(Camera, plan);
        var outlinesWait = showGhost || renderManager.Selection.HasQueuedOutlines;
        // From under the surface a splash is behind it, so it goes in first, into the scene the surface is seen through
        if (Camera.IsEyeInWater) renderManager.FluidSplashes.Render(Camera, splashes);
        renderManager.Terrain.RenderWorldTranslucent(Camera, outlinesWait, channelsWait || splashes.Count > 0 || sheetsWait);
        if (sheetsWait) renderManager.ShoreSheets.Render(Camera);
        renderManager.Channels.RenderWater(Camera);
        if (!Camera.IsEyeInWater) renderManager.FluidSplashes.Render(Camera, splashes);
        SetGlow(renderManager, false);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.WaterPass);
        FrameProfiler.End(ProfileSection.WaterPass);

        // The outline the selection pass queued goes over the translucent surfaces: drawn under them, the water
        // composed its refracted, absorbed and mirrored look over it and the outline of a block in or beside water was
        // all but lost. It tests against the depth copied before the water (SelectionPasses.RenderQueuedOutlines),
        // so solid terrain still hides it, and goes before the clouds and the depthless particles, which cover it.
        if (outlinesWait)
        {
            FrameProfiler.Begin(ProfileSection.SelectPass);
            renderManager.GpuTimer.BeginGpuPass(ProfileSection.SelectPass);
            renderManager.Selection.RenderQueuedOutlines(Camera, renderManager.Terrain.CopiedSceneDepth);
            if (showGhost)
                renderManager.Ghost.Render(_world.Ghost, Camera, renderManager.Terrain.CopiedSceneDepth, BlockAt,
                    _chunkManager.ColumnSource);
            renderManager.GpuTimer.EndGpuPass(ProfileSection.SelectPass);
            FrameProfiler.End(ProfileSection.SelectPass);
        }

        // Clouds blend too, so they go after water has written its depth
        RenderClouds(renderManager, beforeWater: false);

        // The structure's missing blocks write their depth, so the clouds behind them go first and show through
        if (showGhost)
        {
            FrameProfiler.Begin(ProfileSection.SelectPass);
            renderManager.GpuTimer.BeginGpuPass(ProfileSection.SelectPass);
            renderManager.Ghost.RenderBlocks(Camera);
            renderManager.GpuTimer.EndGpuPass(ProfileSection.SelectPass);
            FrameProfiler.End(ProfileSection.SelectPass);
        }

        // So do the missing parts of the machines being built
        renderManager.Stations.BuildingSites.RenderMissing(Camera);

        // The fossil part in hand, where a pedestal near by would take it, on the same terms
        renderManager.Fossils.RenderHeld(Camera, Inventory.SelectedBlockId, Inventory.OffhandId);

        // The depthless blended particles draw last, after the clouds, because none of them writes
        // depth: a cloud painted after them would cover every leaf and ember in front of it, since
        // the depth buffer still holds whatever is behind the particle rather than the particle.
        // Drawing them here lets the clouds' own depth pre-pass do the occluding - a particle in
        // front of a cloud passes the test and blends over it, one behind it is hidden - while the
        // terrain and water depth already in the buffer still hides particles behind them.
        // Bubbles ride along: they need the water pass' depth (they only exist submerged, where
        // the clouds went ahead of the water) and used to be the only pass drawn at this point.
        FrameProfiler.Begin(ProfileSection.EntityPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.EntityPass);
        renderManager.Billboards.RenderFootprints(Camera, _world.Particles.Footprints.Prints);
        renderManager.Billboards.RenderLeafParticles(Camera, _leaves.Particles);
        SetGlow(renderManager, true);
        // The lava's bubbles write depth too
        renderManager.Billboards.RenderLavaBubbles(Camera, _world.Ambient.LavaBubbles);
        // The burning blocks first: their flames write depth, so the embers and smoke they throw sort against them
        renderManager.Billboards.RenderBlockFires(Camera, _world.Fires, _chunkManager);
        renderManager.Billboards.RenderFireParticles(Camera, _fire);
        // Lava embers are a second batch; the renderer re-uploads with BufferSubData, so two
        // calls a frame are safe. The batches are not depth-sorted against each other, which
        // only matters where campfire and lava smoke overlap (cosmetic).
        renderManager.Billboards.RenderFireParticles(Camera, _lavaFire);
        renderManager.Billboards.RenderFireParticles(Camera, _torchFire);
        SetGlow(renderManager, false);
        renderManager.Billboards.RenderBubbleParticles(Camera, _bubbles.Particles);
        // The circles' spells: solid strips here, with the glow on for the ones that shine (a flame), the light ones below
        SetGlow(renderManager, true);
        var spellSprites = _world.Feedback?.Sprites();
        if (spellSprites != null) renderManager.Billboards.RenderSpellSprites(Camera, spellSprites, additive: false);
        // The foam under the falls, a list of its own, then the sprite particles likewise: a shot's parted air and chips here, the altar's lights below
        var spriteParticles = _world.Ambient.Sprites.Sprites();
        renderManager.Billboards.RenderSpriteParticles(Camera, _world.Ambient.FoamSprites(), additive: false);
        renderManager.Billboards.RenderSpriteParticles(Camera, spriteParticles, additive: false);
        // Slice trails: additive and depthless like the embers, so they go here after the clouds;
        // never drawn in the mirror or the shadow pass
        renderManager.Billboards.RenderSliceTrails(Camera, _sliceTrails.Active, Now);
        // Spell beams' lasers and the staffs' flares: additive like the trails, each blooming by its element's glow.
        // A held channel's beam is put on its staff's tip as that is posed for this very frame.
        if (spellSprites != null) renderManager.Billboards.RenderSpellSprites(Camera, spellSprites, additive: true);
        renderManager.Billboards.RenderSpriteParticles(Camera, spriteParticles, additive: true);
        // An echo ping's marks, over the stone that hides them
        if (_world.Feedback?.ThroughWalls() is { Count: > 0 } marks)
        {
            renderManager.Billboards.RenderSpellSprites(Camera, marks, additive: false, throughWalls: true);
            renderManager.Billboards.RenderSpellSprites(Camera, marks, additive: true, throughWalls: true);
        }
        if (_world.Feedback is { } feedback)
            renderManager.Billboards.RenderSpellBeams(Camera, feedback.Beams.Active, feedback.Channels.Anchored(),
                feedback.Flares(), Now);
        renderManager.Billboards.RenderSpellBeams(Camera, [], _world.Ambient.BossBeams, [], Now);
        SetGlow(renderManager, false);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.EntityPass);
        FrameProfiler.End(ProfileSection.EntityPass);

        // Additive sun shafts on top of the finished underwater view; it re-reads the depth
        // buffer, so it has to follow everything that writes depth
        FrameProfiler.Begin(ProfileSection.RaysPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.RaysPass);
        renderManager.Screen.RenderUnderwaterRays(Camera);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.RaysPass);
        FrameProfiler.End(ProfileSection.RaysPass);

        // Godrays: the same march over dry air when the sun is in view; also after everything that
        // writes depth, since it reads the scene depth. The mist goes first in the same row, so the
        // shafts show through it
        FrameProfiler.Begin(ProfileSection.GodraysPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.GodraysPass);
        renderManager.Screen.RenderMist(Camera);
        // Healthbars, damage numbers, name tags and notice pips are depthless blended billboards: drawn before
        // the water and clouds, those would paint over them even when the bar is in front, and
        // drawn before the mist, it would veil them by the depth of whatever stands behind them
        // (the whole sky's worth for a bar seen against the sky). They carry their own distance fog.
        renderManager.Screen.BindSceneForBillboards();
        renderManager.Billboards.RenderEntityHealthbars(Camera, Mobs);
        renderManager.Billboards.RenderSignTexts(Camera, _world.Stations.Signs, _chunkManager);
        renderManager.Billboards.RenderPedestalPlates(Camera, _world.Stations.Pedestals.Standing);
        renderManager.Billboards.RenderDummySigns(Camera, _world.Dummies.All);
        renderManager.Billboards.RenderNameTags(Camera, _remotePlayers);
        renderManager.Billboards.RenderDamageNumbers(Camera, DamageNumbers);
        if (_goblins != null)
            renderManager.Billboards.RenderNoticePips(Camera, _goblins.Goblins);
        renderManager.Screen.RenderPrecipitation(Camera);
        renderManager.Screen.RenderGodrays(Camera);
        // The sun dazzle shares the godrays' row: one more full-screen draw toward the sun, over
        // the shafts and everything else
        renderManager.Screen.RenderSunDazzle(Camera);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.GodraysPass);
        FrameProfiler.End(ProfileSection.GodraysPass);

        // Bloom: the glow buffer blurred and added onto the scene before the tonemap
        FrameProfiler.Begin(ProfileSection.BloomPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.BloomPass);
        renderManager.Screen.RenderBloom();
        renderManager.GpuTimer.EndGpuPass(ProfileSection.BloomPass);
        FrameProfiler.End(ProfileSection.BloomPass);

        // Last world pass: tonemap the linear HDR scene target into the default framebuffer.
        // The UI draws after this, straight onto that gamma framebuffer.
        FrameProfiler.Begin(ProfileSection.PostPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.PostPass);
        renderManager.Screen.RenderPostProcess(_health.DamageFlash, _world.Shows?.ConqueredEffects.Shockwaves);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.PostPass);
        FrameProfiler.End(ProfileSection.PostPass);
    }

    /// <summary>
    /// Draws the HUD. <paramref name="showProfiler"/> adds the frame-timing table under the FPS
    /// counter (the same flag that turns the debug console logging on). <paramref name="circle"/> is the
    /// circle screen, <paramref name="waystone"/> the waystone screen and
    /// <paramref name="forge"/> the anvil's recipe list, <paramref name="sideConfig"/> the wrench's side configuration and
    /// <paramref name="baitMenu"/> the fishing rod's bait menu, <paramref name="sign"/> the sign's edit screen,
    /// <paramref name="chestFilter"/> the magnifying glass's search, <paramref name="orbTable"/> the orb table's,
    /// <paramref name="compassPanel"/> the compass's and <paramref name="stationTools"/> a crafting station's tools, each drawn over the HUD while open; the local player's reel
    /// minigame bar rides the HUD while a fish is on.
    /// </summary>
    internal void RenderUI(RenderManager renderManager, InventoryView view, float time,
        int fps, bool showProfiler, bool showCoordinates = true, PauseMenuView? menu = null,
        SettingsMenuView? settings = null, CircleScreenView? circle = null, WaystoneView? waystone = null,
        ForgeView? forge = null, MapScreenView? mapScreen = null, SideConfigView? sideConfig = null,
        BaitMenuView? baitMenu = null, SignView? sign = null, ChestFilterView? chestFilter = null,
        OrbTableView? orbTable = null, CompassPanelView? compassPanel = null, StationToolsView? stationTools = null)
    {
        renderManager.UiPasses.RenderUI(_window!, Inventory, view, time, fps, showProfiler, Camera, showCoordinates, menu, settings,
            _health.Health, _health.Breath.Fraction, _health.Mana.Fraction, _health.DamageFlash, _hotbarName, _hotbarPops, LightingTime, Toast, _world.Hud.PickupFeed, LeftClick.Crosshair, LeftClick.LookAt,
            _staffSlot.Label(Inventory), _health.Effects.Mask, circle, _health.Max, _world.ChestPanel, waystone, BossSelection.Nearest(Mobs, Camera.Position), forge,
            UpdateMap(mapScreen), sideConfig, baitMenu, _world.Angling.LocalBar,
            showProfiler ? DebugInfo() : null, _health.Exposure, sign, chestFilter, _world.Shows?.DungeonHud.Strip, orbTable, compassPanel, stationTools, SiteSignNow());
    }

    private (int X, int Y, int Z)? AimedCell => LeftClick.HasSelectedBlock ? LeftClick.SelectedBlockPosition.BlockCell() : null;

    // What a building site under the crosshair says of itself, null for anything else
    private SiteSign? SiteSignNow() =>
        _world.SiteGhost.Plan == null && AimedCell is { } cell && _world.Stations.Sites.At(cell) is { } site
            ? SiteSign.Of(site, Inventory, Camera.IsCreative)
            : null;

    // The surface biome under the eye, and the cave biome where it stands in one
    private string EyeBiomeName()
    {
        var surface = LocalPlayer.EyeInBambooForest ? "Bamboo forest" : LocalPlayer.EyeSurfaceBiome.ToString();
        return LocalPlayer.EyeCaveBiome == CaveBiome.Plain ? surface : $"{surface}   cave {LocalPlayer.EyeCaveBiome}";
    }

    // The X overlay's info block: the eye biome (a client's is mirrored from the server's status), the light at the eye
    // cell and the player's chunk, local cell and facing. Built only while the overlay is up.
    private string[] DebugInfo()
    {
        var eye = Camera.Position;
        // The sample is normalized (0..1); the overlay shows the stored 0..15 levels.
        var light = EntityLight.Sample(_chunkManager, eye);
        return DebugInfoLines.Build(Camera.Position, Camera.Yaw, Camera.Pitch, EyeBiomeName(),
            (light.Sun * 15f, light.Block * 15f));
    }

    /// <summary>
    /// The world's map, built on first use: the saved explored map (<see cref="MapSaveCodec"/>, written by
    /// <c>WorldPersistence</c>; a connected client's from its <see cref="ClientMapCache"/> file) imported, and the chunk
    /// manager's remeshes marking its columns.
    /// </summary>
    internal MapTracker EnsureMap()
    {
        if (_mapTracker != null) return _mapTracker;
        var tracker = new MapTracker(new ChunkMapCells(_chunkManager));
        var saved = _world.Persistence.ClientMapPath is { } cache
            ? ClientMapCache.Read(cache)
            : MapSaveReader.Read(_world.SaveStore);
        if (saved != null)
            tracker.Import(saved);
        _chunkManager.ChunkMeshed += chunk =>
            tracker.MarkChunkDirty((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
        return _mapTracker = tracker;
    }

    /// <summary>
    /// The frame's map step: builds the tracker on first use (<see cref="EnsureMap"/>), advances it to the camera,
    /// collects the pins and keeps a following map screen on the player.
    /// </summary>
    private MapFrame? UpdateMap(MapScreenView? screen)
    {
        if (screen == null) return null;
        var tracker = EnsureMap();
        var deltaTime = double.IsNaN(_mapTime) ? 0f : (float)(Now - _mapTime);
        _mapTime = Now;
        var eye = Camera.Position;
        using (TraceRecorder.Zone("map.scan"))
            tracker.Update(eye, deltaTime);
        _mapPins.Collect(tracker.Reveal.ShownLayer, eye, Camera.Yaw, _remotePlayers, Mobs, Inventory.Waystones, _marksOf ??= Inventory.MarksOf,
            Inventory.DungeonMarks, _world.ClientMirror?.SelfId is > 0 and var self ? TameBond.MirrorKey(self) : "",
            _world.LocalPlayer.Waypoints);
        var focus = new Vector2(eye.X, eye.Z);
        screen.Follow(focus);
        return new MapFrame(tracker, _mapPins.Pins, focus, screen);
    }

    // The glow buffer as a draw buffer, only while the bloom is on (a zero Bloom setting skips the
    // pass, so nothing need write it)
    private static void SetGlow(RenderManager renderManager, bool on) =>
        renderManager.Targets.SetGlowWrites(on && GameSettings.Bloom > 0f);

    // The sky, timed with the frame's lighting, whose GPU row it has always been in
    private void RenderSky(RenderManager renderManager)
    {
        FrameProfiler.Begin(ProfileSection.Lighting);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.Lighting);
        renderManager.Sky.RenderSceneSky(Camera);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.Lighting);
        FrameProfiler.End(ProfileSection.Lighting);
    }

    // The far terrain, timed. A sealed cave (the walk never left the drawn chunks) cannot see it, nor can a view that
    // reaches nothing sky-lit, since the far terrain draws only its sky-facing shell
    private void RenderLod(RenderManager renderManager)
    {
        FrameProfiler.Begin(ProfileSection.LodPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.LodPass);
        if (_chunkManager.CaveCull.SeesBeyondLoaded && _chunkManager.CaveCull.SeesSky)
            renderManager.Terrain.RenderLod(Camera, _lodManager.RegionList);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.LodPass);
        FrameProfiler.End(ProfileSection.LodPass);
    }

    // The opaque chunks, timed
    private void RenderChunks(RenderManager renderManager)
    {
        FrameProfiler.Begin(ProfileSection.WorldPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.WorldPass);
        renderManager.Terrain.RenderWorld(Camera, _chunkManager.CullTable, _chunkManager.CaveCull);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.WorldPass);
        FrameProfiler.End(ProfileSection.WorldPass);
    }

    // The cloud pass, timed; SkyPasses.RenderClouds draws on only one of the frame's two calls
    private void RenderClouds(RenderManager renderManager, bool beforeWater)
    {
        FrameProfiler.Begin(ProfileSection.CloudPass);
        renderManager.GpuTimer.BeginGpuPass(ProfileSection.CloudPass);
        renderManager.Sky.RenderClouds(Camera, beforeWater);
        renderManager.GpuTimer.EndGpuPass(ProfileSection.CloudPass);
        FrameProfiler.End(ProfileSection.CloudPass);
    }

    // The pop of the cell at blockPos, still holding blockId, grown by grow: the cell's own chunk geometry
    private void RenderPop(RenderManager renderManager, Vector3 blockPos, ushort blockId, float grow)
    {
        if (_pop.TryBuild(_chunkManager, blockPos, blockId, grow, _world.Stations.Power))
            renderManager.Selection.RenderBlockPop(Camera, _pop.Vertices, _pop.Indices, blockPos);
    }

    // The cracks of the blocks somebody mined and left standing (BlockWear), or that another player is mining now; the
    // one under the local player's own tool draws with the selection, on the popping block
    private void RenderWornBlocks(RenderManager renderManager)
    {
        const float range = PlayerConfig.BlockWearDrawBlocks;
        foreach (var worn in _chunkManager.Wear.Blocks)
        {
            var cell = new Vector3(worn.X, worn.Y, worn.Z);
            if (LeftClick.IsBreaking && LeftClick.BreakingBlockPosition == cell
                || Vector3.DistanceSquared(cell, Camera.Position) > range * range
                || !_chunkManager.TryGetCell(worn.X, worn.Y, worn.Z, out var id, out var state) || id != worn.BlockId)
                continue;
            var hardness = Mining.HardnessOf(id, state);
            if (hardness > 0f)
                renderManager.Selection.RenderBlockBreaking(Camera, cell, worn.Damage / hardness, blockId: id,
                    boxes: CrackBoxesAt(cell, id));
        }
    }

    // The boxes the cracks are drawn on: the block's, but only the drum in the middle of a big wheel, whose own boxes are
    // the round disc it is met by, spokes, gaps and all
    private BlockHitbox[] CrackBoxesAt(Vector3 blockPos, ushort blockId)
    {
        if (!WheelShape.IsWheelCell(blockId)) return HitboxesAt(blockPos, blockId);
        var cell = blockPos.BlockCell();
        var hub = WheelCells.HubAt(_chunkManager, cell);
        var apart = new Vector3(hub.X - cell.X, hub.Y - cell.Y, hub.Z - cell.Z);
        var drum = WheelShape.DrumOf(blockId, _chunkManager.GetStateGlobal(cell.X, cell.Y, cell.Z));
        return [new BlockHitbox(drum.Min + apart, drum.Max + apart)];
    }

    // The shimmer over the block the open codex could study here (ScanGlowPass), on the whole of a multiblock; over it, the
    // crack of a block being mined stays readable alone
    private void RenderScanGlow(RenderManager renderManager)
    {
        var hold = _world.Scans.Hold;
        BlockHitbox[]? boxes = null;
        var cell = Vector3.Zero;
        if (!Camera.Scene.IsViewing && !LeftClick.IsBreaking && hold is { Candidate: { Kind: ScanTargetKind.Block } block, CandidateVerdict: ScanVerdict.New })
        {
            cell = new Vector3(block.X, block.Y, block.Z);
            var id = Edits.BlockIdAt(cell);
            boxes = WholeBlock.OutlineAt(_chunkManager, id, block.X, block.Y, block.Z).Boxes;
            // A wheel's outline is its disc: it is lit by the box round that
            if (boxes.Length == 0) boxes = CrackBoxesAt(cell, id);
        }
        if (boxes != null || renderManager.ScanGlow.IsFading)
            renderManager.ScanGlow.Render(Camera, cell, boxes, hold.Filling ? hold.Fill : 0f, Now);
    }

    /// <summary>
    /// Hitboxes for the face highlight (and, wheels aside, the break overlay): the cell's drawn shape resolved
    /// from the live world exactly as the raycast aims at it (see <see cref="BlockShape"/>).
    /// </summary>
    private BlockHitbox[] HitboxesAt(Vector3 blockPos, ushort blockId) =>
        WholeBlock.BoxesAt(_chunkManager, blockId, (int)blockPos.X, (int)blockPos.Y, (int)blockPos.Z);
}
