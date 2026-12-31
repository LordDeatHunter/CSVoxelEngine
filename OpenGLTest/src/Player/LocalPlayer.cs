using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Quests;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Particles;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Glide;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Guard;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.Status;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.Whips;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Player;

/// <summary>
/// The local player's survival and body: the spawn settle, health, death and respawn, the body
/// model and its secondary motion, the hurt and punch feedback, and the apply of a saved player.
/// Owned by <see cref="World"/>, which builds it before its chunk manager exists, so the methods
/// that read chunks take the manager per call, as the camera's update does; main thread only.
/// </summary>
internal sealed class LocalPlayer
{
    private readonly World _world;
    private readonly PlayerHealth _health;
    private readonly GroundDust _dust;
    private readonly BlockDebrisSystem _debris;
    private readonly List<Mob> _mobs;
    private readonly bool _serverMode;
    private readonly bool _clientMode;

    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private Inventory Inventory => _world.Inventory;
    private HudToast Toast => _world.Hud.Toast;
    private double LightingTime => _world.Clock.LightingTime;

    /// <summary>The local player hit <paramref name="mob"/> with something it threw or shot.</summary>
    internal void NoteStruck(Mob mob) => _health.NoteStruck(mob);

    /// <summary>This player's climate gauges (a scenario's <c>climate</c> step sets them).</summary>
    internal ClimateExposure Climate => _health.Exposure;

    internal LocalPlayer(World world, PlayerHealth health, GroundDust dust, BlockDebrisSystem debris, List<Mob> mobs,
        bool serverMode, bool clientMode)
    {
        _world = world;
        _health = health;
        _dust = dust;
        _debris = debris;
        _mobs = mobs;
        _serverMode = serverMode;
        _clientMode = clientMode;
        Arrival = new PlayerArrival(world.Camera, ResetFall);
        // A client's log is the server's mirror and a server's camera is nobody: neither progresses itself
        var authoritative = !serverMode && !clientMode;
        _localContext = new PlayerContext(Inventory) { Camera = Camera, Health = _health, Quests = authoritative ? Quests : null };
        Guard = new LocalGuard(world, health, debris, authoritative);
        if (!authoritative) return;
        Quests.Completed += QuestToasts.Push;
        _health.Struck = mob => CreatureDiscovery.Note(Inventory, mob);
    }

    /// <summary>The local player's guard: raised and lowered by the right-click input, played and worn here.</summary>
    internal LocalGuard Guard { get; }

    /// <summary>The local player's quest progress: advanced in singleplayer, a mirror of the server's on a client.</summary>
    internal QuestLog Quests { get; } = new(QuestRegistry.Book);

    /// <summary>The quest-complete cards waiting for the HUD (<see cref="UpdateQuestToasts"/>).</summary>
    internal QuestToastQueue QuestToasts { get; } = new();

    /// <summary>The quest book's open page, pans and zooms; kept while the world is open and saved in singleplayer.</summary>
    internal QuestViewData QuestView { get; private set; } = new();

    /// <summary>Starts listening to the inventory's gains; the world calls it once the saved player and any
    /// starter kit are in, so neither completes a quest. Singleplayer only.</summary>
    internal void BindQuests()
    {
        if (!_serverMode && !_clientMode)
            Quests.Bind(Inventory);
    }

    /// <summary>Advances the toast card on screen, playing the quest sound as each card slides in, and shows the climate's
    /// line (<see cref="ClimateWarnings"/>) the frame a gauge fills.</summary>
    internal void UpdateQuestToasts(float deltaTime)
    {
        if (QuestToasts.Step(deltaTime) != null)
            _world.Sounds.Play(SfxLibrary.QuestCompleteGroup);
        // The climate's line rides the same per-frame hook: the gauges are stepped in singleplayer and mirrored on a
        // client, so both toast the same moment
        if (_climateWarnings.Observe(_health.Exposure) is { } line)
            Toast.Show(line);
    }

    private readonly ClimateWarnings _climateWarnings = new();
    // The climate read at the body (singleplayer only; a client mirrors the server's gauges)
    private readonly ClimateProbe _climateProbe = new();

    /// <summary>
    /// A client mirrors the server's quest snapshot, toasting each quest it newly completes; the first
    /// snapshot after joining only restores, so a returning player is not toasted for old quests.
    /// </summary>
    internal void ApplyQuestSnapshot(QuestSaveData data)
    {
        if (_questsSynced)
            foreach (var quest in Quests.NewlyCompletedIn(data))
                QuestToasts.Push(quest);
        _questsSynced = true;
        Quests.Import(data);
    }

    private bool _questsSynced;

    /// <summary>The quest progress and book view as <c>player.json</c> stores them.</summary>
    internal QuestSaveData CaptureQuests()
    {
        var data = Quests.Export();
        data.View = QuestView;
        return data;
    }

    /// <summary>Whether the player rests on real ground at the spawn (or a saved pose placed it).</summary>
    internal bool SpawnSettled => _spawnSettled;

    /// <summary>Whether a respawn eye is known (restored from the save or taken once settled).</summary>
    internal bool HasRespawnEye => _hasRespawnEye;

    /// <summary>Where a death respawns the player, valid while <see cref="HasRespawnEye"/>.</summary>
    internal Vector3 RespawnEye => _respawnEye;

    /// <summary>The item in hand this frame, as the body model last read it.</summary>
    internal ushort HeldId => _heldId;

    /// <summary>Whether the hand holds anything this frame (a stack or a tool instance).</summary>
    internal bool HasHeld => _hasHeld;

    /// <summary>The item in the left hand this frame, as the body model last read it.</summary>
    internal ushort OffhandId => _offhandId;

    /// <summary>Whether the left hand holds anything this frame.</summary>
    internal bool HasOffhand { get; private set; }

    /// <summary>
    /// Records the spawn column from the camera's starting position; a <c>VOXEL_SPAWN</c> override
    /// counts as settled at once.
    /// </summary>
    internal void RecordSpawn()
    {
        // A restored pose already settled the spawn: holding it over a surface search would freeze a player saved
        // in a cave, in hell or over a void, where no surface is ever found
        if (_spawnSettled)
            return;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VOXEL_SPAWN")))
        {
            _spawnSettled = true;
            return;
        }
        var guess = Camera.Position;
        Arrival.BeginSurface(guess.X, guess.Z, guess.Y - Camera.EyeHeight);
    }

    /// <summary>Marks the spawn settled (a client starts at its server's spawn).</summary>
    internal void MarkSpawnSettled()
    {
        _spawnSettled = true;
        Arrival.Cancel();
    }

    /// <summary>Holds the player over a destination still streaming in and lands it on real ground: the spawn, a
    /// respawn, a command teleport, a waystone landing.</summary>
    internal PlayerArrival Arrival { get; }

    /// <summary>Forgets the fall in progress, so a teleport (a waystone arrival) lands as a teleport, never a drop.</summary>
    internal void ResetFall(float feet) => _fall.Reset(feet, grounded: false);

    /// <summary>Forgets the walk cycle's previous position, so a whole load never reads as one step.</summary>
    internal void ForgetPreloadPosition() => _hasPrevCamPos = false;

    private readonly ContactTicker _contact = new();

    private Vector3 _prevCamPos;
    private bool _hasPrevCamPos;
    private ushort _heldId;
    private ushort _offhandId;
    private bool _hasHeld;

    // The local player as a PlayerContext: this world's own inventory, aimed by its camera.
    // Refreshed from the camera by LocalContext() before every use, so it never allocates.
    private readonly PlayerContext _localContext;

    // Reused per frame: the feet of the local player and of every remote one (BellowsSquash)
    private readonly List<Vector3> _playerFeet = [];

    // True once the player rests on real ground at the spawn. The camera's initial position is only a
    // heightmap guess (pre-carve, see SpawnOverrides.SpawnPosition), so the spawn is an arrival that
    // holds the player until the column has loaded (see PlayerArrival).
    private bool _spawnSettled;

    // The sun's elevation last frame, for the dawn watch behind the day toast
    private float _lastSunElevation;
    private bool _sunElevationKnown;

    /// <summary>The death line posted on the first dead frame, waiting for the UI to drain it into
    /// the chat (<see cref="TakeDeathMessage"/>); null while alive.</summary>
    private string? _pendingDeathMessage;

    /// <summary>
    /// Takes the pending death message (see <see cref="DeathMessages"/>) once: the UI shows it as a
    /// system chat line. Null when nobody died since the last call.
    /// </summary>
    internal string? TakeDeathMessage()
    {
        var message = _pendingDeathMessage;
        _pendingDeathMessage = null;
        return message;
    }
    private readonly FallTracker _fall = new();
    private Vector3 _respawnEye;
    private bool _hasRespawnEye;

    /// <summary>
    /// Applies a parsed <see cref="PlayerSaveCodec.FileName"/> field by field: a saved position
    /// restores the pose and marks the spawn settled (a restored player is never relocated to the
    /// surface), and without one the modes still apply at the current pose. The respawn eye is
    /// restored when present, and the inventory, health and mana through
    /// <see cref="SavedPlayerPools.Apply"/> (known parts before mana). The lighting clock waits for the
    /// Loading -> Playing flip (<see cref="World.FinishLoading"/>).
    /// </summary>
    internal void ApplySavedPlayer(PlayerSaveData saved)
    {
        if (saved.Position is { Length: 3 } p)
        {
            Camera.RestoreState(new Vector3(p[0], p[1], p[2]), saved.Yaw ?? Camera.Yaw, saved.Pitch ?? Camera.Pitch,
                saved.Creative ?? false, saved.Flying ?? false);
            MarkSpawnSettled();
        }
        else
        {
            Camera.RestoreState(Camera.Position, Camera.Yaw, Camera.Pitch, saved.Creative ?? false, saved.Flying ?? false);
        }

        if (saved.RespawnEye is { Length: 3 } r)
        {
            _respawnEye = new Vector3(r[0], r[1], r[2]);
            _hasRespawnEye = true;
        }

        SavedPlayerPools.Apply(saved, Inventory, _health);
        if (saved.Quests == null) return;
        Quests.Import(saved.Quests);
        if (saved.Quests.View is not { } view) return;
        view.DropBrokenPages();
        QuestView = view;
    }

    // The eye the last health update saw: the lily pad rule needs the move's direction (LilyPads.CellsToBreak)
    private Vector3? _padPreviousEye;

    // A cactus pricks the body beside it, thorns the body moving through them (ContactTicker); creative and flying are
    // immune. Singleplayer only: a client mirrors the server's pool, and a server's players tick their own
    // (ServerPlayer.TickStatus).
    private void UpdateContact(float deltaTime, ChunkManager chunkManager)
    {
        if (_serverMode || _clientMode) return;
        var immune = Camera.IsCreative || Camera.IsFlying;
        var feet = Camera.Position - new Vector3(0f, Camera.EyeHeight, 0f);
        var touch = immune
            ? default
            : ContactDamage.Touching(chunkManager, feet, PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight);
        var damage = _contact.Tick(deltaTime, touch, feet, out var carrier);
        if (damage > 0)
            _health.TakeDamage(damage, DamageSource.Cactus);
        if (carrier != null)
            StatusEffects.Apply(_health, immune, carrier.Effect!, carrier.EffectScale);
    }

    /// <summary>
    /// Applies what the worn gear changes to this player: the health pool (every mode, so a client's hearts
    /// scale), the mana pool where it is simulated (<paramref name="simulatesMana"/>; a client mirrors its server's),
    /// the walk speed (the cold's slowdown too, off the own or mirrored gauge) and the air jump. Called every frame, cheap: the stats and abilities are cached until the
    /// worn set changes.
    /// </summary>
    internal void ApplyGear(bool simulatesMana)
    {
        _health.ApplyGear(Inventory.Equipment, simulatesMana);
        Camera.GearMoveFactor = Inventory.Equipment.Stats.MoveFactor;
        Camera.ClimateMoveFactor = _health.Exposure.MoveFactor;
        Camera.GearAirJump = Inventory.Equipment.Has(GearAbility.AirJump);
        Camera.GearSpringJump = Inventory.Equipment.Has(GearAbility.SpringJump);
        // A dead body lets go of any ledge and falls (singleplayer, and a client from its mirrored health)
        Camera.GearLedgeClimb = !_health.IsDead && Inventory.Equipment.Has(GearAbility.LedgeClimb);
        // A dead body lets go of the hook too, and one in the grapple slot is what [R] throws
        Camera.GearGrapple = _health.IsDead ? null : Inventory.Equipment.Grapple;
        Camera.GearGlide = _health.IsDead ? null : Inventory.Equipment.Glider?.Info.Glide;
        Camera.GearWaterSight = Inventory.Equipment.Has(GearAbility.ClearWaterSight);
        Camera.GearNightVision = Inventory.Equipment.Has(GearAbility.NightVision);
        Camera.IsWispFriend = Inventory.Equipment.Has(GearAbility.WispFriend);
        Camera.FeetCovered = Inventory.Equipment.Wears(GearSlot.Feet);
        Camera.HeldItem = Inventory.SelectedCount > 0 ? Inventory.SelectedBlockId : (ushort)0;
    }

    // Seconds until the next scan for crafting stations
    private float _stationScanClock;

    /// <summary>Rescans the crafting stations round the local player's eye every
    /// <see cref="PlayerConfig.CraftingStationScanSeconds"/>, in singleplayer and on a client alike, so the Craft tab
    /// offers a station's recipes beside one (<see cref="CraftingStations"/>).</summary>
    internal void UpdateCraftingStations(float deltaTime)
    {
        _stationScanClock -= deltaTime;
        if (_stationScanClock <= 0f) ScanCraftingStations();
    }

    /// <summary>Rescans them at once: opening the [E] panel does, since a panel that pauses the world stops the
    /// clocked scan.</summary>
    internal void ScanCraftingStations()
    {
        _stationScanClock = PlayerConfig.CraftingStationScanSeconds;
        _world.Interactions.Upgrades.RefreshNear(Inventory, Camera.Position);
    }

    /// <summary>
    /// Once a frame before the camera moves: holds the player over a destination still loading, and lands it once
    /// it is in (<see cref="PlayerArrival"/>). The spawn counts as settled on the frame the spawn's arrival lands.
    /// </summary>
    internal void UpdateArrival(ChunkManager chunkManager, double deltaTime)
    {
        Arrival.Update(chunkManager, deltaTime);
        // Landed, or canceled by somebody else's teleport (a scenario), which leaves the spawn where it was put
        if (!Arrival.IsArriving)
            _spawnSettled = true;
    }

    /// <summary>The local player as a <see cref="PlayerContext"/>, refreshed from the camera.</summary>
    internal PlayerContext LocalContext()
    {
        _localContext.Eye = Camera.AimEye;
        _localContext.Forward = Camera.AimViewDirection;
        _localContext.ViewDirection = Camera.ViewDirection;
        _localContext.IsCreative = Camera.IsCreative;
        return _localContext;
    }

    /// <summary>
    /// The local player's body for this frame: the held item, and the walk cycle driven by real
    /// horizontal speed so the limbs keep up with sprint and swim instead of playing a fixed-rate
    /// loop. Flying poses no stride, so it feeds zero speed and the limbs ease back to rest. The
    /// punch, slice and throw animations run inside it.
    /// </summary>
    internal void UpdatePlayerModel(double deltaTime, ChunkManager chunkManager)
    {
        var camPos = Camera.Position;
        // The bellows under any player's feet squash, and the ones just left swell back (display only)
        _playerFeet.Clear();
        _playerFeet.Add(camPos with { Y = camPos.Y - Camera.EyeHeight });
        foreach (var remote in _world.Others.Players)
            _playerFeet.Add(remote.Eye with { Y = remote.Eye.Y - Camera.EyeHeight });
        _world.Stations.Smithing.Bellows.Update((float)deltaTime, chunkManager, _playerFeet, PlayerPhysics.PlayerRadius);
        var horizontalSpeed = 0f;
        var headingForward = 0f;
        var headingSide = 0f;
        var totalSpeed = 0f;
        if (_hasPrevCamPos && deltaTime > 0.0)
        {
            var step = camPos - _prevCamPos;
            horizontalSpeed = new Vector3(step.X, 0f, step.Z).Length() / (float)deltaTime;
            totalSpeed = step.Length() / (float)deltaTime;
            // The velocity along and across the body's facing, which tips a swimmer toward its heading.
            var yaw = MathUtils.ToRadians(Camera.PlayerYaw);
            var fx = MathF.Cos(yaw);
            var fz = MathF.Sin(yaw);
            headingForward = (step.X * fx + step.Z * fz) / (float)deltaTime;
            headingSide = (-step.X * fz + step.Z * fx) / (float)deltaTime;
        }
        _prevCamPos = camPos;
        _hasPrevCamPos = true;
        var previousHeld = _heldId;
        _heldId = Inventory.SelectedBlockId;
        // Swapping what is in hand dips the arm and springs it back up (not on the first frame).
        if (_equipTracked && _heldId != previousHeld) Player.NotifyEquip();
        _equipTracked = true;
        _hasHeld = _heldId != 0 && (Inventory.SelectedCount > 0 || Inventory.SelectedToolInstance > 0);
        Player.HoldingItem = _hasHeld;
        Player.HoldingLantern = _hasHeld && Simulation.Lanterns.LanternState.IsLantern(_heldId);
        var heldBow = _hasHeld ? ItemRegistry.TryGet(_heldId)?.Bow : null;
        Player.HoldingBow = heldBow != null;

        _world.Scans.Hold.Update((float)deltaTime);
        Player.NockedAmmoId = heldBow != null ? BowShot.AmmoIn(heldBow, Inventory) : (ushort)0;
        // A held right-click pouring a crucible into a mold brings it down and tips it there (PourPose)
        var pouring = Simulation.Crucibles.PourView.LocalPouring(_world.RightClick.PourHoldCell,
            _world.LeftClick.HasSelectedBlock ? _world.LeftClick.SelectedBlockPosition : null, _world.Stations.Casting, Inventory,
            out var pourEnd);
        Player.SetPour(pouring, pourEnd);
        // A held right-click tapping a rubber tree holds the sap extractor to the hole (ReachPose)
        var tap = Simulation.Tapping.TapDrips.LocalHole(_world);
        // and one milking holds the bucket out under the udder
        var milked = _world.RightClick.MilkedIntoOffhand ? null : Simulation.Milking.MilkStream.LocalAnimal(_world);
        Player.SetTap(tap != null || milked != null, tap is { } hole
            ? Content.Shapes.TapHoles.HolePoint(hole.X, hole.Y, hole.Z, hole.Face,
                _world.GetChunkManager().GetStateGlobal(hole.X, hole.Y, hole.Z))
            : milked?.UdderPoint() ?? default);
        // A disabled offhand (a two-handed item in the main hand) is drawn empty
        _offhandId = Inventory.OffhandUsable ? Inventory.OffhandId : (ushort)0;
        HasOffhand = _offhandId != 0 && Inventory.OffhandCount > 0;
        Player.HoldingOffhand = HasOffhand;
        var bookInHand = _hasHeld && Magic.Book.HeldBook.IsAny(_heldId);
        Player.Book.InLeftHand = !bookInHand && HasOffhand && Magic.Book.HeldBook.IsAny(_offhandId);
        Player.Book.Holding = Player.Book.InLeftHand || (bookInHand && !Inventory.OffhandActive);
        Player.HoldingOffhandLantern = HasOffhand && Simulation.Lanterns.LanternState.IsLantern(_offhandId);
        // The shoulder camera shows the body from outside, where it trails the look; first person
        // and orbit (which turns the body itself) keep it on the look.
        Player.BodyYawLags = Camera.IsShoulderSurf && !Camera.IsOrbit;
        // A dodge's lean shows wherever the body is seen from outside; the first-person body stays under the eye
        Player.DodgeLeans = Camera.ShoulderBlend > 0f;
        Player.SetLook(Camera.PlayerYaw, Camera.Pitch);
        var animSpeed = Camera.IsFlying ? 0f : horizontalSpeed;
        // How deep the body stands (WaterImmersion): wading walks with no water pose, floating at the
        // surface takes the upright float pose and only an eye under water swims
        var waterPhase = Camera.IsFlying ? WaterPhase.Dry : Camera.WaterPhase;
        var climbing = Camera.IsClimbing && !Camera.IsFlying;
        // A ledge holds the body as the ground does: the hang and climb pose is the whole of it
        var ledge = Camera.Ledge;
        var supported = Camera.IsGrounded || Camera.IsFlying || waterPhase >= WaterPhase.Float || climbing
                        || ledge.IsActive;
        Player.SetLedge(ledge.IsActive ? ledge.Progress : null, ledge.Grip.WallYaw, Camera.Yaw);
        if (Camera.Seat is { } seat) Player.SetRide(Entities.Taming.RiderPose.Astride, seat.Yaw, Vector3.Zero);
        else if (Camera.Ride is { } ride)
            // The view does not roll with the mount, so neither does the body seen from its own eye
            Player.SetRide(ride.Spec.Pose, RidePose.YawOf(ride.Mount.Facing), ride.Sway,
                Quaternion.Slerp(Quaternion.Identity, ride.Tilt, Camera.ShoulderBlend));
        else Player.SetRide(null, 0f, Vector3.Zero);
        // A ledge caught grips it with a leathery creak (the others hear it from the hold's report, ClientMirror)
        if (ledge.GrabCount != _lastLedgeGrabs && !_serverMode)
            _world.Sounds.Play(SfxLibrary.EquipGroup, LedgeConfig.GrabVolume);
        _lastLedgeGrabs = ledge.GrabCount;
        // The hook: the left arm reaches along its rope while it is out; a throw whizzes and a bite clanks into its
        // block (the others hear them from the hook's report, ClientMirror)
        var hook = Camera.Grapple;
        // The arm turns toward the hook in third person only: in first person it would fill the view (the rope still runs
        // from the fist); the others always see it (RemotePlayer)
        Player.SetGrapple(hook.State != GrappleState.Idle && Camera.IsShoulderSurf, hook.Tip);
        if (hook.ThrowCount != _lastGrappleThrows && !_serverMode) _world.Sounds.Play(SfxLibrary.GrappleThrowGroup);
        if (hook.BiteCount != _lastGrappleBites && !_serverMode)
            GrappleSounds.Bite(_world.Sounds, hook.Tip, chunkManager);
        _lastGrappleThrows = hook.ThrowCount;
        _lastGrappleBites = hook.BiteCount;
        if (hook.StrikeCount != _lastHookStrikes && !_serverMode) HookStrikes.Local(_world, hook);
        _lastHookStrikes = hook.StrikeCount;
        // The glider: both arms hold it overhead, and it rustles open and shut (the others hear theirs from ClientMirror)
        var glide = Camera.Glide;
        Player.SetGlide(glide.IsOpen, glide.Bank, glide.SpeedShare, glide.Profile?.Parachute == true);
        if (glide.OpenCount != _lastGlideOpens && !_serverMode)
            _world.Sounds.Play(GlideRules.OpenSfx, GlideConfig.RustleVolume);
        if (glide.FoldCount != _lastGlideFolds && !_serverMode)
            _world.Sounds.Play(GlideRules.FoldSfx, GlideConfig.RustleVolume);
        _lastGlideOpens = glide.OpenCount;
        _lastGlideFolds = glide.FoldCount;
        // A swim stroke the physics just started thrusts the arms out on the same frame.
        var strokes = Camera.SwimStrokeCount;
        if (strokes != _lastSwimStrokes) Player.TriggerSwimStroke();
        _lastSwimStrokes = strokes;
        // A dodge the physics just started drops the body into its slide on the same frame
        var dodges = Camera.Dodge.Count;
        if (dodges != _lastDodges)
        {
            Player.StartDodge(Camera.Dodge.Direction);
            if (!_serverMode) _world.Sounds.Play(SfxLibrary.SwooshGroup);
        }
        _lastDodges = dodges;
        // The cloud boots' air jump the physics just took poofs its cloud ring out from under the feet
        var airJumps = Camera.AirJumpCount;
        if (airJumps != _lastAirJumps)
            _world.Ambient.AirJumpPoof(Camera.Position - new Vector3(0f, Camera.EyeHeight, 0f), own: true);
        _lastAirJumps = airJumps;
        if (!_serverMode) Guard.Update((float)deltaTime);
        Player.SetGuard(_health.Guard.RaiseProgress, _health.Guard.Offhand,
            _health.Guard.Profile?.RaisedRotation ?? default);
        Player.Update((float)deltaTime, animSpeed, Camera.IsSprinting, supported,
            Camera.VerticalVelocity, Camera.IsSneaking, waterPhase >= WaterPhase.Float,
            headingForward, headingSide, floating: waterPhase == WaterPhase.Float,
            flying: Camera.IsFlying, flightSpeed: totalSpeed, climbing: climbing);
        // A hit-stop holds the punch pinch with the arm (read by the camera's next update)
        Camera.HoldPunchFov = Player.IsHitStopped;
        // The throw being wound up narrows the view with the arm (ThrowZoom, the camera's next update)
        // (a drawn bow narrows it the same way)
        Camera.ThrowCharge = Player.ThrowCharge ?? Player.BowCharge;
        // The dust a landing or a sprinting footfall kicks up: cosmetic, so a headless server spawns none
        if (!_serverMode)
        {
            Player.Eating.EmitBites(Player, _heldId, _offhandId, Camera.Position, Camera.PlayerYaw, Camera.Pitch,
                Player.FirstPersonBack * (1f - Camera.ShoulderBlend), _debris, _world.Sounds, local: true);
            Player.Wrap.Emit(Player, Camera.Position, Camera.PlayerYaw, Camera.Pitch,
                Player.FirstPersonBack * (1f - Camera.ShoulderBlend), _world.Particles.Fire, _world.Sounds, local: true,
                viewerLook: Camera.ShoulderBlend < 0.5f ? Camera.Forward : null);
            foreach (var remote in _world.Others.Players)
            {
                remote.Model.Eating.EmitBites(remote.Model, remote.HeldId, remote.OffhandId, remote.Eye, remote.Yaw,
                    remote.Pitch, 0f, _debris, _world.Sounds, local: false);
                remote.Model.Wrap.Emit(remote.Model, remote.Eye, remote.Yaw, remote.Pitch, 0f, _world.Particles.Fire, _world.Sounds,
                    local: false);
            }
            _dust.UpdatePlayer(Camera, Player.WalkPhase, horizontalSpeed, chunkManager, _debris);
            _world.Particles.Footsteps.UpdatePlayer(Camera, Player.WalkPhase, horizontalSpeed, chunkManager, _world.Sounds);
        }
    }

    private int _lastSwimStrokes;
    private int _lastDodges;
    private int _lastAirJumps;
    private int _lastLedgeGrabs;
    private int _lastGrappleThrows;
    private int _lastGrappleBites;
    private int _lastHookStrikes;
    private int _lastGlideOpens;
    private int _lastGlideFolds;

    private bool _equipTracked;

    /// <summary>Scenario seam: takes health off the local player's pool (the hearts, the damage flash
    /// and the low-health vignette all follow it), so a script can film the low-health HUD.</summary>
    internal void DamagePlayer(int amount) => _health.TakeDamage(amount);

    /// <summary>Scenario seam: makes the player's model play one reaction or swing, so a script can film it;
    /// <paramref name="draw"/> is how far the bow of a <c>shoot</c> was drawn.</summary>
    internal void TestPlayerAction(string action, float draw)
    {
        switch (action)
        {
            case "hurt": NotifyPlayerHurt(fromMob: false); break;
            case "punch": PunchSwing(); break;
            case "slice": Player.StartSlice(1); break;
            case "slicereturn": Player.StartSlice(-1); break;
            case "cut": Player.StartSword(SwordSwing.Cut, Combat.SwordPace(Inventory.MainHandItem)); break;
            case "backcut": Player.StartSword(SwordSwing.BackCut, Combat.SwordPace(Inventory.MainHandItem)); break;
            case "chop": Player.StartSword(SwordSwing.Chop, Combat.SwordPace(Inventory.MainHandItem)); break;
            case "axesplit": Player.StartAxeSplit(); break;
            case "hammerstrike": Player.StartHammerStrike(PlayerModel.SwordDuration(SwordSwing.HammerStrike)); break;
            case "reap": Player.StartSword(SwordSwing.ScytheReap); break;
            // The held whip wound up, let go and brought down unstruck: the look alone, as another player's shows here
            case "whipraise" when HeldWhip is { } whip: Player.Whip.Raise(whip); break;
            case "whiplash" when HeldWhip is { } whip: Player.Whip.Lash(whip); break;
            case "whiplower": Player.Whip.Lower(); break;
            // A dodge's slide pose alone (the body is not carried anywhere)
            case "slideleft": Player.StartDodge(DodgeDirection.Left); break;
            case "slideright": Player.StartDodge(DodgeDirection.Right); break;
            case "slideback": Player.StartDodge(DodgeDirection.Back); break;
            case "axechop": Player.StartAxeChop(AxeChopSeconds(Mining.BlockHitGapSeconds(ItemRegistry.TryGet(Inventory.SelectedBlockId)))); break;
            case "equip": Player.NotifyEquip(); break;
            case "charge": Player.StartThrowCharge(); Player.UpdateThrowCharge(1f); break;
            case "release": Player.ReleaseThrow(1f); break;
            // A bow drawn to full and held, then let go (the world drives the same through RightClickAction)
            case "draw": Player.StartUseCharge(UsePose.Bow); Player.UpdateUseCharge(1f); break;
            // The same draw held part-way: the string hand just on the string, and half pulled
            case "nock": Player.StartUseCharge(UsePose.Bow); Player.UpdateUseCharge(0.3f); break;
            case "halfdraw": Player.StartUseCharge(UsePose.Bow); Player.UpdateUseCharge(0.6f); break;
            case "loose": Player.CancelUseCharge(); break;
            // Looses the held bow's arrow at that draw (ammo spent as a release would) and plays the release
            case "shoot": _world.Throws.ShootFor(LocalContext(), draw, offhand: false); Player.CancelUseCharge(); break;
            // The staff cast's gesture only (the scenario's cast op fires a real bolt)
            case "cast": CastSwing(); break;
            // Launches the selected throwable at full charge (the model plays its own release separately)
            case "throw": _world.Throws.ThrowFor(LocalContext(), 1f); Player.ReleaseThrow(1f); break;
            case "die": Player.DeathFall = 1f; Camera.DeathProgress = 1f; break;
            case "revive": Player.DeathFall = 0f; Camera.DeathProgress = 0f; break;
            // The death screen's button, after a real death ("damage" on the player)
            case "respawn": RespawnPrompt.Request(); break;
        }
    }

    private WhipProfile? HeldWhip => ItemRegistry.TryGet(Inventory.SelectedBlockId)?.Whip;

    /// <summary>How heavy a mining swing with a tool of hit gap <paramref name="toolGapSeconds"/> is, 0..1: from the bare
    /// hand's pace (no weight) up to a tool half a second slower; a heavier swing takes longer and leans harder.</summary>
    internal static float SwingWeight(float toolGapSeconds) =>
        MathUtils.InverseLerp(Mining.BlockHitGapSeconds(null), Mining.BlockHitGapSeconds(null) + 0.5f, toolGapSeconds);

    /// <summary>Keep an axe chop legible at either extreme of the hit cadence.</summary>
    internal static float AxeChopSeconds(float hitGapSeconds) =>
        Math.Clamp(hitGapSeconds, PlayerConfig.AxeChopMinSeconds, PlayerConfig.AxeChopMaxSeconds);

    // A swing of the fist: the arm throws the jab and the view pinches in for a beat. Returns the
    // swing's weight, which a connecting punch's hit-stop reads.
    internal float PunchSwing(bool chopStarted = false)
    {
        // A slower tool swings heavier: from the bare hand's pace (no weight) up to a tool with
        // a long hit gap.
        // A slowing status effect lengthens the swing's pace (an axe chop takes longer) but not its
        // weight, which stays the tool's own.
        var held = ItemRegistry.TryGet(Inventory.SelectedBlockId);
        var toolGap = Mining.BlockHitGapSeconds(held);
        var gap = Mining.BlockHitGapSeconds(held,
            (Camera.Effects?.AttackFactor ?? 1f) * Inventory.Equipment.Stats.MiningFactor);
        var weight = SwingWeight(toolGap);
        // An axe chops: one swing paced to its hits (the click loop starts it early, so the blow comes
        // down as the hit lands, and says so with chopStarted)
        if (Mining.IsAxe(held))
        {
            if (!chopStarted) Player.StartAxeChop(AxeChopSeconds(gap));
        }
        else if (Mining.IsPickaxe(held))
        {
            Player.SwingPickaxe(gap, Inventory.OffhandActive);
        }
        else
        {
            Player.Punch(weight, Inventory.OffhandActive);
        }
        Camera.PunchFov(-0.8f - 0.8f * weight);
        return weight;
    }

    /// <summary>The staff cast's gesture: the staff raised and thrust forward (folded toward the body for a cast
    /// <paramref name="onSelf"/>), with a light view pinch.</summary>
    internal void CastSwing(bool onSelf = false)
    {
        Player.Cast(Inventory.OffhandActive, onSelf);
        Camera.PunchFov(SpellConfig.CastFovKickDegrees);
    }

    /// <summary>A blow of the world's own on the local player outside its survival tick (a falling block): the damage, a
    /// shake sized by it and the hurt sound and flinch. Authoritative singleplayer only.</summary>
    internal void TakeBlow(int damage, DamageSource source)
    {
        var before = _health.Health;
        _health.TakeDamage(damage, source);
        if (_health.Health >= before) return;
        Camera.AddShake(Math.Clamp((before - _health.Health) / 40f, 0.2f, 1f));
        NotifyPlayerHurt(fromMob: false);
    }

    /// <summary>
    /// Plays the player's hurt feedback: the torso flinches away from the blow and the view rolls
    /// and dips. <paramref name="fromMob"/> finds the nearest living mob and reads the blow's
    /// direction off it; a fall or lava burn has none and just rocks the body back. A blow folds an open glider.
    /// </summary>
    internal void NotifyPlayerHurt(bool fromMob)
    {
        Camera.Glide.Fold();
        _world.Sounds.Play(_health.IsDead ? SfxLibrary.PlayerDeathGroup : SfxLibrary.PlayerHurtGroup);
        if (!fromMob)
        {
            Player.Hurt(0f);
            Camera.AddHitKick(Vector3.Zero, 0.5f);
            return;
        }

        Mob? nearest = null;
        var best = 8f * 8f;
        foreach (var mob in _mobs)
        {
            var d = Vector3.DistanceSquared(mob.Position, Camera.Position);
            if (d >= best) continue;
            best = d;
            nearest = mob;
        }

        if (nearest == null)
        {
            Player.Hurt(0f);
            Camera.AddHitKick(Vector3.Zero, 0.5f);
            return;
        }

        var toMob = new Vector3(nearest.Position.X - Camera.Position.X, 0f, nearest.Position.Z - Camera.Position.Z);
        if (toMob.LengthSquared() < 1e-6f)
        {
            Player.Hurt(0f);
            return;
        }

        toMob = Vector3.Normalize(toMob);
        var forward = Camera.GetForwardVector();
        forward.Y = 0f;
        var fromFront = forward.LengthSquared() > 1e-6f ? Vector3.Dot(toMob, Vector3.Normalize(forward)) : 0f;
        Player.Hurt(fromFront);
        Camera.AddHitKick(-toMob);
    }

    /// <summary>The player's waypoints in this world.</summary>
    internal WaypointBook Waypoints { get; } = new();

    /// <summary>The player just died: the death waypoint moves to where they fell.</summary>
    internal void MarkDeath()
    {
        var feet = VoxelCoords.BlockCellOf(Camera.Position with { Y = Camera.Position.Y - Camera.EyeHeight });
        Waypoints.MarkDeath(feet.X, feet.Y, feet.Z, $"day {Clock.DayNumber(LightingTime)} {Clock.Readout(LightingTime)}");
    }

    /// <summary>The death screen's state: the death plays, then the player stays down until they ask to respawn.</summary>
    internal RespawnPrompt RespawnPrompt { get; } = new();

    /// <summary>The line the death screen shows ("Player fell from a high place"); null while alive.</summary>
    internal string? DeathLine { get; private set; }

    // The eye's cave biome probe, memoized per cell (singleplayer only)
    private readonly EyeCaveBiomeProbe _caveProbe = new();

    /// <summary>The cave biome at the eye (CB-3): computed in singleplayer by <see cref="UpdateHealth"/>,
    /// mirrored from the server's status on a client (<see cref="MirrorCaveBiome"/>), plain otherwise.</summary>
    internal CaveBiome EyeCaveBiome { get; private set; }

    /// <summary>How strongly the underground jungle's haze glows at the eye (<c>UnderJungleLand.EyeGlow</c>), from the
    /// same probe or the same status.</summary>
    internal byte EyeCaveGlow { get; private set; }

    /// <summary>A client takes the eye's cave biome and its glow the server's status reports.</summary>
    internal void MirrorCaveBiome(CaveBiome biome, byte glow) => (EyeCaveBiome, EyeCaveGlow) = (biome, glow);

    // The eye's surface biome probe, memoized per column (singleplayer only)
    private readonly EyeSurfaceBiomeProbe _surfaceProbe = new();

    /// <summary>The surface biome under the eye, whose own air the sky, fog and mist take: computed in singleplayer by
    /// <see cref="UpdateHealth"/>, mirrored from the server's status on a client (<see cref="MirrorSurfaceBiome"/>).</summary>
    internal Biome EyeSurfaceBiome { get; private set; }

    /// <summary>Whether the eye is over a bamboo forest, from the same probe or the same status.</summary>
    internal bool EyeInBambooForest { get; private set; }

    /// <summary>A client takes the eye's surface biome the server's status reports.</summary>
    internal void MirrorSurfaceBiome(Biome biome, bool inBambooForest) =>
        (EyeSurfaceBiome, EyeInBambooForest) = (biome, inBambooForest);

    /// <summary>Kills the player outright (<c>/kill</c>), whatever its mode or armor: the next
    /// <see cref="UpdateHealth"/> plays the death. False when it is already dead.</summary>
    internal bool Kill()
    {
        if (_health.IsDead) return false;
        _health.Kill();
        return true;
    }

    /// <summary>
    /// First-cut survival tick, after <see cref="Camera.Update"/> so grounded state is fresh:
    /// tracks the fall from its highest feet position, burns in lava, decays the damage
    /// flash, and, once the death screen's RESPAWN is chosen, respawns at the respawn eye keeping
    /// the inventory. A multi-block jump in one frame
    /// is a teleport (spawn settle, scripts), never a fall. Landing in water cushions the
    /// fall; creative and flight skip every damage source.
    /// </summary>
    internal void UpdateHealth(float deltaTime, ChunkManager chunkManager)
    {
        ApplyGear(simulatesMana: true);
        // The eye's cave biome (CB-3), even while dead. UpdateHealth never runs on a client or a server, so no
        // worldgen is read there: a client mirrors the byte from its status
        EyeCaveBiome = _caveProbe.Update(chunkManager.WorldSource, Camera.Position);
        EyeCaveGlow = _caveProbe.Glow;
        EyeSurfaceBiome = _surfaceProbe.Update(chunkManager.WorldSource, Camera.Position);
        EyeInBambooForest = _surfaceProbe.InBambooForest;
        if (_spawnSettled && !_hasRespawnEye)
        {
            _respawnEye = Camera.Position;
            _hasRespawnEye = true;
        }

        _world.Actions.BreakSwumPads(LocalContext(), _padPreviousEye ?? Camera.Position, Camera.Position,
            PlayerBodyProbe.InWater(Camera.Position, chunkManager) && !Camera.IsFlying, Camera.IsSprinting);
        _padPreviousEye = Camera.Position;

        var beforeHp = _health.Health;
        var feet = Camera.Position.Y - Camera.EyeHeight;
        // A bounce block (PlayerPhysics sprang the body back up), a soft-landing block under the feet or a
        // platform mob that caught the body cushioned the landing: it still counts as a landing, but bills no damage;
        // a fall under a fall-immune effect (a collapsing tower's featherfall) is free too
        var damage = _fall.Observe(feet, Camera.IsGrounded, Camera.IsFlying, Camera.IsInWater, Camera.IsCreative,
            FallTracker.DefaultMaxStepBlocks,
            cushioned: Camera.IsOnPlatform || PlayerBodyProbe.LandingCushioned(Camera.Position, chunkManager),
            fallImmune: _health.Effects.FallImmune,
            caught: PlayerBodyProbe.HoldsFall(Camera.Position, chunkManager) || Camera.Ledge.IsActive || Camera.Ride != null
                    || Camera.Grapple.IsAttached || Camera.Glide.IsOpen || Camera.Seat != null);
        // Worn no_fall_damage gear negates the blow inside PlayerHealth.TakeDamage; the landing still counts
        if (damage > 0)
            _health.TakeDamage(damage, DamageSource.Fall);
        // A landing on a bellows works the bloomery beside it, more the farther the body fell
        if (_fall.LandedDrop > 0f && !Camera.IsInWater)
        {
            _world.Stations.PressBellows(Camera.Position with { Y = feet }, PlayerPhysics.PlayerRadius, _fall.LandedDrop);
            _world.Landmarks.TrampleEggSacs(LocalContext(), Camera.Position with { Y = feet }, _fall.LandedDrop);
            // The landing is heard by what it came down on, louder the farther the fall (a server's players hear
            // each other's from their accepted states)
            LandingSfx.Sound(_world.Sounds, chunkManager, _world.Mobs, Camera.Position with { Y = feet },
                PlayerPhysics.PlayerRadius, _fall.LandedDrop, own: true);
        }

        _health.UpdateLava(deltaTime, Camera.IsInLava, Camera.IsCreative || Camera.IsFlying);
        if (_health.UpdateHotCarry(deltaTime, HotCarry.Count(Inventory), Camera.IsCreative || Camera.IsFlying))
            Toast.Show(HotCarry.Warning);
        if (_health.UpdateHotGround(deltaTime, HotGround.Under(Camera.Position, chunkManager),
                Camera.IsCreative || Camera.IsFlying || Camera.Ride != null || Camera.Seat != null))
            Toast.Show(HotGround.Warning);
        _health.UpdateCampfire(PlayerBodyProbe.OnLitCampfire(Camera.Position, _world.Stations.Campfires)
                               || PlayerBodyProbe.InBlockFire(Camera.Position, _world.Fires),
            Camera.IsCreative || Camera.IsFlying);
        _health.UpdateBreath(deltaTime, PlayerBodyProbe.CannotBreathe(Camera.Position, chunkManager),
            Camera.IsCreative || Camera.IsFlying || Camera.Ride != null
            || Camera.Seat != null);
        // Not while the player is still being set down somewhere: the cells there are only coming in
        _health.UpdateSuffocation(deltaTime, BodyCollision.HeadStuck(Camera.Position, chunkManager),
            Camera.IsImmune || Camera.Ride != null || Camera.Seat != null || !_spawnSettled || Arrival.IsArriving);
        UpdateContact(deltaTime, chunkManager);
        _health.Update(deltaTime);
        _health.UpdateRegen(deltaTime, Camera.IsSprinting, Camera.IsCreative || Camera.IsFlying);
        // Singleplayer only: a client mirrors its server's mana and a server ticks ServerPlayer.TickStatus
        _health.UpdateMana(deltaTime);
        // Singleplayer only, like the mana: a client's gauges are the server's mirror. Only water cools (never oil)
        var climate = _climateProbe.Sample(deltaTime, chunkManager, Camera.Position,
            PlayerBodyProbe.InWetFluid(Camera.Position, chunkManager),
            ClimateSurroundings.SkyOf(_world), ClimateSurroundings.FiresOf(_world));
        _health.UpdateClimate(deltaTime, climate, Camera.IsCreative || Camera.IsFlying);
        // Singleplayer only, like the mana: a client's effects are the server's mirror
        _health.UpdateEffects(deltaTime, Camera.IsCreative || Camera.IsFlying);

        // The day toast: the line appears the moment the sun rises through dawn, once a day
        var elevation = DayCycle.SunDirection(LightingTime).Y;
        if (_sunElevationKnown && DayToast.CrossedDawn(_lastSunElevation, elevation))
            Toast.Show($"Day {Clock.DayNumber(LightingTime)}");
        _lastSunElevation = elevation;
        _sunElevationKnown = true;

        if (_health.Health < beforeHp)
        {
            Camera.AddShake(Math.Clamp((beforeHp - _health.Health) / 40f, 0.2f, 1f));
            NotifyPlayerHurt(fromMob: false);
        }

        RespawnPrompt.Update(deltaTime, _health.IsDead);
        Camera.IsDead = _health.IsDead;
        Camera.HealthFraction = _health.Health / (float)_health.Max;
        if (!_health.IsDead)
        {
            _pendingDeathMessage = null;
            DeathLine = null;
            return;
        }

        // The first dead frame posts the death line once; GameplayInput drains it into the chat
        if (DeathLine == null)
        {
            DeathLine = DeathMessages.For("Player", _health.LastSource, _health.LastKiller);
            _pendingDeathMessage = DeathLine;
            // A client marks its own when its server says it died, and a server's player is nobody
            if (!_serverMode && !_clientMode) MarkDeath();
        }

        // The death plays first: the view tips over and the body falls. Then the player stays down
        // under the death screen until they ask to respawn.
        var progress = MathUtils.Clamp01(RespawnPrompt.DeadSeconds / RespawnPrompt.DelaySeconds);
        Camera.DeathProgress = progress;
        Player.DeathFall = progress;
        if (!RespawnPrompt.Requested)
            return;

        RespawnPrompt.Reset();
        Camera.DeathProgress = 0f;
        Player.DeathFall = 0f;
        _health.Respawn();
        Camera.IsDead = false;
        var home = _hasRespawnEye ? _respawnEye : Camera.Position;
        // Held until the cells there are in, and lifted out of anything built over the spot since
        Arrival.BeginAt(home - new Vector3(0f, Camera.EyeHeight, 0f));
        Log.WriteLine("Respawned");
    }

    /// <summary>Scenario seam: applies a status effect to the local player's own pool, refused while
    /// the camera is immune (creative, flying) or the player is dead (see
    /// <see cref="StatusEffects.Apply(PlayerHealth, bool, string, float)"/>).</summary>
    internal bool ApplyPlayerEffect(string effectName, float durationScale) =>
        StatusEffects.Apply(_health, Camera.IsImmune, effectName, durationScale);

    /// <summary>Current HP, 0-100, drawn as 10 hearts in the HUD.</summary>
    public int Health => _health.Health;

    /// <summary>The air under water as a share of a full lung, 0..1; the HUD's bubbles.</summary>
    public float AirShare => _health.Breath.Fraction;

    /// <summary>The local player's mana pool (what a waystone trip needs over half of).</summary>
    public PlayerMana Mana => _health.Mana;
}
