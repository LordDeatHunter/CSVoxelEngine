using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Charcoal;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The left-click action and the target it works on: the crosshair raycast that picks the
/// targeted block (with the face, box and aim a client's intents carry), hit-based mining with its
/// pop and break overlay, the attack-first punch, the short blade's slice combo and the sword's
/// three-swing chain, the HUD crosshair and look-at label read from them, and the punch and swings
/// a server lands for a connected player. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class LeftClickAction
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly BlockDebrisSystem _debris;
    private readonly LeafParticleSystem _leaves;
    private readonly List<Vector3> _shudderCells = [];
    private readonly List<(Vector3 Cell, ushort Id)> _shudderLeaves = [];
    private readonly HitMarker _hitMarker;
    private readonly List<Mob> _mobs;
    private readonly bool _clientMode;

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private Inventory Inventory => _world.Inventory;
    private BlockEditor Edits => _world.Edits;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;
    private MobStrikes Strikes => _world.Strikes;

    internal LeftClickAction(World world, ChunkManager chunkManager, BlockDebrisSystem debris, LeafParticleSystem leaves,
        HitMarker hitMarker, List<Mob> mobs, bool clientMode)
    {
        _leaves = leaves;
        _world = world;
        _chunkManager = chunkManager;
        _debris = debris;
        _hitMarker = hitMarker;
        _mobs = mobs;
        _clientMode = clientMode;
        Rails = new RailMining(world, debris, hitMarker, clientMode);
    }

    /// <summary>The left click on laid track: the section aimed at and its breaking.</summary>
    internal RailMining Rails { get; }

    /// <summary>Whether the crosshair raycast found a block this frame.</summary>
    internal bool HasSelectedBlock => _hasSelectedBlock;

    /// <summary>The cell of the block under the crosshair.</summary>
    internal Vector3 SelectedBlockPosition => _selectedBlockPosition;

    /// <summary>The outward normal of the face the crosshair raycast entered the block through.</summary>
    internal Vector3 SelectedFaceNormal => _selectedFaceNormal;

    /// <summary>Which of the targeted block's hitboxes the crosshair raycast hit.</summary>
    internal int SelectedBoxIndex => _selectedBoxIndex;

    /// <summary>The empty cell beyond the edge of the block underfoot that a crouched right-click with a block in hand
    /// would fill (<see cref="CrouchBridge"/>), where the outline draws instead of on the targeted block; null when
    /// the aim does not bridge. Mining still works on <see cref="SelectedBlockPosition"/>.</summary>
    internal Vector3? BridgeCell => _bridgeCell;

    /// <summary>The outward face of the block underfoot that <see cref="BridgeCell"/> lies against.</summary>
    internal Vector3 BridgeFace => _bridgeFace;

    /// <summary>Whether a block is being mined (hit-based, survival only).</summary>
    internal bool IsBreaking => _isBreaking;

    /// <summary>The cell of the block being mined.</summary>
    internal Vector3 BreakingBlockPosition => _breakingBlockPosition;

    /// <summary>The id of the block being mined.</summary>
    internal ushort BreakingBlockId => _breakingBlockId;

    /// <summary>Whether the cell being mined shows its progress as an eaten-away face (a natural trunk or
    /// limb cell with a side bite, thin or full), so the crack overlay stays off for it.</summary>
    internal bool ShowsEatenFace =>
        _isBreaking && _breakNatural
        && _chunkManager.ChopDamage.TryGet((int)_breakingBlockPosition.X, (int)_breakingBlockPosition.Y,
            (int)_breakingBlockPosition.Z, out var chop) && chop.Face != WoodDamage.NoFace;

    /// <summary>
    /// Fires this frame's crosshair raycast: the targeted block, its face and box, and the head ray
    /// a client's break intents carry. Water is aimed through unless the held item scoops it.
    /// </summary>
    internal void UpdateSelection()
    {
        _hasSelectedBlock = Camera.Raycast(World.InteractionReach, _chunkManager,
            out _selectedBlockPosition, out _selectedFaceNormal, out _selectedBoxIndex,
            includeFluids: ItemRegistry.TryGet(Inventory.SelectedBlockId)?.TargetsFluids ?? false);
        _selectedAimDirection = Camera.LastAimDirection;
        Rails.UpdateAim();

        // The crouched right-click places a held block straight away (RightClickAction), bridging when the aim does
        _bridgeCell = null;
        if (Camera.IsSneaking && Inventory.CanPlaceSelected && Inventory.HeldItem is BlockItem
            && CrouchBridge.TryTarget(Camera.AimEye, _selectedAimDirection, World.InteractionReach, _chunkManager,
                out var support, out _bridgeFace))
            _bridgeCell = support + _bridgeFace;
    }

    // A hit makes the block jump out and settle back. Kept below BlockHitSeconds so the
    // pop always finishes before the next hit restarts it.
    private const float BlockPopSeconds = 0.15f;

    // Absolute growth in blocks the mined block gains at the peak of a hit, added to the
    // block's hitbox on every axis rather than multiplied, so tiny blocks pop by the same
    // amount as full cubes instead of barely moving
    private const float BlockPopGrow = 0.12f;

    private bool _hasSelectedBlock;
    private Vector3 _selectedBlockPosition;
    private Vector3 _selectedFaceNormal;
    private int _selectedBoxIndex;
    private Vector3? _bridgeCell;
    private Vector3 _bridgeFace;
    private bool _isBreaking;
    // What the held button works on until it comes up: mobs first (true), or blocks alone (false), so a mob that runs or
    // jumps past the aim never stops the mining. Null until the press has met either
    private bool? _holdFights;
    private Vector3 _breakingBlockPosition;
    private ushort _breakingBlockId;
    private ushort _breakingHeldId;
    private float _breakDamage;
    private float _breakHardness;
    private float _breakPower;
    private float _breakHitSeconds = Mining.DefaultBlockHitGapMs / 1000f;
    private bool _breakAllowed;
    private float _hitTimer;
    // An axe's chop already started ahead of the coming hit, so the blow lands with it
    private bool _chopStarted;
    // A natural tree's wood keeps its chop damage for good (WoodDamage): the break is of such a cell, the
    // state byte it was started with, and the side face the crosshair hit (-1 for a top or bottom)
    private bool _breakNatural;
    private byte _breakState;
    private int _breakFace;
    // The rest of a wide trunk's row, which shares every hit (ChopRow)
    private IReadOnlyList<(int X, int Y, int Z)> _breakRow = [];
    private float _popElapsed = BlockPopSeconds;

    // Swing cadence: seconds since the last swing or block hit, the left-click attack running on the held item's
    // pace. It keeps counting while the button is up, so releasing and pressing again never skips the wait (no
    // spam-clicking past the pace); infinity until the first swing, so that one lands at once.
    private float _punchTimer = float.PositiveInfinity;
    private float _punchGap = Mining.DefaultHitGapMs / 1000f;

    // Slice attack (AttackPattern.Slice): the two-phase combo, one click-buffered return swing,
    // and the per-swing latch that lands its damage once at the impact frame.
    private readonly SliceCombo _sliceCombo = new();
    private bool _sliceImpactDone;
    // Sword attack (AttackPattern.Sword): the cut, back cut and chop chain and the same latch.
    private readonly SwordCombo _swordCombo = new();
    private readonly HeavyCharge _heavyCharge = new();
    private bool _swordImpactDone;
    // Previous frame's left-click state, so the combos can see a fresh press.
    private bool _attackWasPressed;
    // The mobs a swing reaches, nearest first (reused every swing, so a swing allocates nothing).
    private readonly List<(float Distance, Mob Mob)> _strikeScratch = [];

    // The head ray the selection raycast fired along (Camera.LastAimDirection), which a client's
    // break intents carry so the server's first-person ray lands on the same cell.
    private Vector3 _selectedAimDirection = -Vector3.UnitZ;

    // Creative mining pace: one block per CreativeBreakRepeatSeconds while the button is held.
    // Infinity while released, so a click breaks at once.
    private float _creativeBreakTimer = float.PositiveInfinity;

    /// <summary>
    /// What the HUD crosshair draws with this frame: the throw charge (the arms spread), the mined
    /// block's break progress (0 in creative or with no target) and the hit marker's alpha.
    /// </summary>
    internal CrosshairState Crosshair =>
        new(Camera.ThrowCharge ?? 0f,
            Camera.IsCreative ? 0f : _isBreaking ? BreakProgress : Rails.IsMining ? Rails.Progress : StumpSplitProgress,
            _hitMarker.Alpha);

    // How far the axe has split the log on the aimed stump, 0..1: the blows taken plus the swing in flight toward the next
    private float StumpSplitProgress
    {
        get
        {
            if (!_hasSelectedBlock || !Mining.IsAxe(HeldItem())) return 0f;
            var (x, y, z) = _selectedBlockPosition.BlockCell();
            if (_world.Stumps.LogAt(x, y, z) is not { } log) return 0f;
            if (BlockType.ById[log.LogId] is not { SplitLoot: not null, SplitHits: > 0 } block) return 0f;
            var swing = 0f;
            if (_splitCell != null)
            {
                var impact = StumpConfig.SplitSwingSeconds * PlayerModel.SwordImpactProgress(SwordSwing.AxeSplit);
                swing = 1f - Math.Clamp(_splitImpactIn / impact, 0f, 1f);
            }
            return Math.Clamp((log.SplitHits + swing) / block.SplitHits, 0f, 1f);
        }
    }

    /// <summary>
    /// The look-at label's state under the crosshair, or null with no target (see
    /// <see cref="LookLabel"/>): the block's name ("Unknown" until its item is obtained or it is studied), whether
    /// the held item can mine it, and the cell, state byte and voxel light the profiler's debug
    /// lines read. A mob the crosshair ray rests on takes the label instead (<see cref="EntityLookLabel.Pick"/>, from the
    /// head along the selection ray's aim): a block nearer on the ray hides the mob and a mob in front of a block wins.
    /// While a span of track is being laid its ghost owns the label: the rails it costs, or the one reason it is refused
    /// (red, as an unmineable block reads). Laid track nearer than the block names itself, red without a pickaxe in hand.
    /// </summary>
    internal LookLabelState? LookAt
    {
        get
        {
            if (_world.Railway.Ghost is { } ghost)
                return new LookLabelState(ghost.Ok ? $"Lay track: {ghost.Rails} rails" : ghost.Reason, Known: true,
                    Mineable: ghost.Ok, ghost.Curve.End, 0, 0, default);
            if (EntityLookLabel.Pick(_mobs, Camera.AimEye, _selectedAimDirection, World.InteractionReach, _chunkManager)
                is { } mob)
                return EntityLookLabel.For(mob, _chunkManager) with
                {
                    Aspects = LookAspects.For(Inventory, ArcanaThings.Mob(mob.Type.Name)),
                };
            if (Rails.IsAimed)
                return new LookLabelState(_world.Railway.NextStart is { NodeId: not 0 } ? "Track: go on from here" : "Track",
                    Known: true, Mineable: Rails.CanMine(HeldItem()) || HeldItem()?.Rail == RailRole.Track,
                    _selectedBlockPosition, 0, 0, default);
            if (!_hasSelectedBlock) return null;
            var (x, y, z) = _selectedBlockPosition.BlockCell();
            // Any cell of a multi-cell block shows the whole object, not the one cell under the crosshair
            var blockId = WholeBlock.IdAt(_chunkManager, x, y, z, out var anchorPos);
            var state = LookLabel.For(blockId, Camera.IsCreative, id => LookLabel.Recognizes(Inventory, id), HeldItem(),
                _chunkManager.GetStateGlobal(x, y, z));
            if (state.Text.Length == 0) return null;
            // A site-locked block reads red while its structure stands, like an unbreakable one
            var mineable = state.Mineable && !_chunkManager.IsUnbreakableAt(blockId, x, y, z);
            return new LookLabelState(state.Text, state.Known, mineable, _selectedBlockPosition,
                blockId, _chunkManager.GetStateGlobal(x, y, z),
                EntityLight.Sample(_chunkManager, _selectedBlockPosition),
                IronWorksDetail(blockId, anchorPos, x, y, z) ?? _world.Towers.Detail(blockId, x, y, z)
                ?? (_world.CharcoalPiles.PileTouching((x, y, z)) is { } pile ? CharcoalPileReadout.Detail(pile) : null),
                StationBarsAt(blockId, anchorPos, x, y, z)
                ?? (_world.CharcoalPiles.PileTouching((x, y, z)) is { } charring ? CharcoalPileReadout.Bars(charring) : null),
                DetailIconAt(blockId, x, y, z),
                Aspects: LookAspects.For(Inventory, ArcanaThings.Of(blockId)));
        }
    }

    // The progress bars of the station under the crosshair (see StationBars), null for anything else
    private List<StationBar>? StationBarsAt(ushort blockId, Vector3 anchor, int x, int y, int z)
    {
        var type = BlockType.ById[blockId];
        if (type == null) return null;
        if (ArcanaWorkProfile.Of(blockId) != null) return ArcanaWorksReadout.Bars(_world.Works, _chunkManager, blockId, (x, y, z));
        var (ax, ay, az) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        if (type.Renderer == BlockRenderer.BranchPile)
            return StationBars.Campfire(_world.Campfires, x, y, z, _chunkManager.GetStateGlobal(x, y, z), type.StackMax);
        if (type.Renderer == BlockRenderer.Quern) return StationBars.Quern(_world.Querns.StateAt(x, y, z));
        if (type.CrucibleStand) return StationBars.StandingCrucible(_world.StandingCrucibles.Peek((x, y, z)));
        if (type.Kiln != null) return StationBars.Kiln(_world.Kilns.StateAt(ax, ay, az));
        if (type.IsFaucet)
            return StationBars.Faucet(_world.Interactions.Smeltery.FurnaceOfFaucet(new Vector3(x, y, z), out var furnace)
                ? _world.Kilns.StateAt((int)furnace.X, (int)furnace.Y, (int)furnace.Z)
                : null);
        if (type.Bloomery != null) return StationBars.Bloomery(_world.Smithing.Bloomeries.StateAt(ax, ay, az));
        if (type.WorkStation != null) return StationBars.WorkStation(_world.Smithing.WorkStations.StateAt(x, y, z));
        if (type.Tanning != null) return StationBars.Vat(_world.Smithing.Vats.StateAt(x, y, z));
        if (type.TapHole != null) return TapReadout.Bars(_world.Taps, _chunkManager, Inventory, x, y, z);
        if (type.Power is { Kind: PowerKind.Machine } power)
            return StationBars.Machine(_world.Machines.StateAt(MachineManager.AnchorOf(_chunkManager, (x, y, z))), power.Seconds,
                _world.Power.SpeedAt((x, y, z)),
                _world.Power.NetworkAt((x, y, z)));
        return StationBars.Mold(blockId, _world.Casting.StateAt(x, y, z));
    }

    // The item a stamp mill, sawmill or quern under the crosshair holds, drawn beside its status line; 0 for anything else
    private ushort DetailIconAt(ushort blockId, int x, int y, int z)
    {
        var type = BlockType.ById[blockId];
        if (type?.Power is { Kind: PowerKind.Machine })
            return _world.Machines.StateAt(MachineManager.AnchorOf(_chunkManager, (x, y, z))) is { Count: > 0 } machine ? machine.InputId : (ushort)0;
        if (type?.Renderer == BlockRenderer.Quern) return _world.Querns.StateAt(x, y, z)?.InputId ?? 0;
        return 0;
    }

    // The status line of the arcana work, bloomery, work station, tanning vat, machine or quern under the crosshair, null for anything else
    private string? IronWorksDetail(ushort blockId, Vector3 anchor, int x, int y, int z)
    {
        var type = BlockType.ById[blockId];
        if (ArcanaWorkProfile.Of(blockId) != null) return ArcanaWorksReadout.Detail(_world.Works, _chunkManager, blockId, (x, y, z));
        if (type?.Bloomery != null && _world.Smithing.Bloomeries.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is { } bloomery)
            return SmithingReadout.Bloomery(bloomery);
        if (type?.WorkStation != null && _world.Smithing.WorkStations.StateAt(x, y, z) is { } station)
            return SmithingReadout.WorkStation(station);
        if (type?.Tanning != null && _world.Smithing.Vats.StateAt(x, y, z) is { } vat)
            return SmithingReadout.Vat(vat);
        if (type?.Power is { Kind: PowerKind.Machine } power)
        {
            // A machine structure keeps its state, pick and recipe under its anchor, whichever cell is looked at
            var cell = MachineManager.AnchorOf(_chunkManager, (x, y, z));
            var pick = _world.Machines.PickAt(cell, power.Machine);
            var state = _world.Machines.StateAt(cell);
            // What it holds is worked by: its pick, or on auto the recipe that takes every stack (a mix names its result)
            var recipe = state is { Held.Count: > 0 } ? _world.Machines.RecipeFor(cell, power.Machine, state) : null;
            var named = pick != MachineRecipes.Auto ? MachineRecipes.For(power.Machine)[pick] : recipe?.Mix != null ? recipe : null;
            return StationBars.MachineDetail(power.Machine, _world.Power.SpeedAt((x, y, z)), state,
                _world.Power.NetworkAt((x, y, z)), named == null ? null : Inventory.DisplayName(named.ResultId),
                recipe == null || state == null ? null : MachineManager.Missing(recipe, state),
                unworkable: state is { Held.Count: > 0 } && recipe == null && MachineKinds.HoldsInput(power.Machine));
        }
        if (type?.Power is { } block)
            return StationBars.PowerDetail(_world.Power.NetworkAt((x, y, z)), _world.Power.SpeedAt((x, y, z)),
                block.Kind == PowerKind.Clutch
                && (_chunkManager.GetStateGlobal(x, y, z) & PowerProfile.ClutchOpenBit) != 0);
        if (type?.Renderer == BlockRenderer.Quern) return StationBars.QuernDetail(_world.Querns.StateAt(x, y, z));
        return null;
    }

    // Break overlay strength. Quantized to whole hits, so it steps with the damage dealt
    // instead of sweeping continuously.
    internal float BreakProgress => _breakHardness > 0f ? _breakDamage / _breakHardness : 0f;

    // Growth of the block being mined: 0 at rest, eased up to BlockPopGrow and back down
    // over BlockPopSeconds after each hit lands
    internal float BlockPopGrowNow =>
        BlockPopGrow * MathUtils.Pulse(_popElapsed / BlockPopSeconds);

    /// <summary>
    /// Lands <paramref name="player"/>'s punch: the nearest mob inside the forward cone from the
    /// player's eye with a clear line of sight takes the held item's <c>entityDamage</c> and a
    /// shove. Returns whether a mob was struck.
    /// </summary>
    internal bool PunchFor(PlayerContext player)
    {
        if (!IsPlaying) return false;
        if (!TryFindPunchTarget(player.Eye, player.ViewDirection, out var target)) return false;
        var held = HeldItem(player.Inventory);
        var fists = player.Inventory.Equipment.BareFists;
        Strikes.StrikeMob(target, Combat.PunchDamage(held, GearDamage(player.Inventory), fists), player.Eye, player.Health,
            shrapnel: ShrapnelFor(held, player.Health), blow: MobBlow.Melee, fists: fists);
        return true;
    }

    /// <summary>
    /// Lands one of <paramref name="player"/>'s slice swings (<paramref name="returnSwing"/>: the
    /// half-power return): the nearest two mobs in the forward hemisphere with a clear line of sight
    /// are struck. Returns how many were.
    /// </summary>
    internal int SliceFor(PlayerContext player, bool returnSwing)
    {
        if (!IsPlaying) return 0;
        CutSwingBlocks(player, cone: false);
        return ApplySliceDamage(player.Eye, player.ViewDirection, HeldItem(player.Inventory), returnSwing, player.Health, GearDamage(player.Inventory));
    }

    /// <summary>
    /// Lands one of <paramref name="player"/>'s sword swings (<see cref="SwordSwings"/>: the cut and
    /// back cut on the nearest few mobs in the forward hemisphere, the chop on the one under the
    /// aim), each with a clear line of sight. Returns how many were struck.
    /// </summary>
    internal int SwordFor(PlayerContext player, SwordSwing swing)
    {
        if (!IsPlaying) return 0;
        CutSwingBlocks(player, SwordSwings.IsCone(swing));
        return ApplySwordDamage(player.Eye, player.ViewDirection, HeldItem(player.Inventory), swing, player.Health, GearDamage(player.Inventory));
    }

    /// <summary>
    /// Drives the left-click action, attack-first. A mob inside the forward punch cone
    /// (see <see cref="Combat"/>) takes the swing - <c>entityDamage</c> plus a shove - and the
    /// block under the crosshair is left alone for as long as one is there; with the cone clear
    /// the block is mined. Mining itself is hit-based: the first hit on a block lands the instant
    /// it is targeted, so a quick tap counts as one hit, then one hit per the held item's pace
    /// while it is held (<see cref="Mining"/>; a bare hand uses the baseline). Each hit removes
    /// the held item's <c>blockDamage</c> from the block's float hardness, and the block breaks
    /// when the damage reaches it. A block whose <c>requiresTool</c> gate refuses the held tool
    /// (wrong kind, or below its required tier) takes 0 damage and shows no progress, though the
    /// swing still plays. A block of hardness 0 breaks on first contact. Damage is discarded when
    /// the target, the held tool or the button changes. A click with no block under the
    /// crosshair still swings the fist. Creative instamines and ignores the gate, but an
    /// unbreakable block never breaks (survival hits on it whiff with no progress).
    /// Call after Update so the selection is current. Does nothing unless the world is playing:
    /// nothing may edit an unloaded world.
    /// </summary>
    /// <summary>
    /// Both hands went to a ledge (<see cref="Player.Ledge.LedgeClimb"/>): the swing in flight and any buffered behind it,
    /// a charging heavy blow, an axe's split blow and a break in progress are all given up, as for a downed player.
    /// </summary>
    internal void StandDown()
    {
        ResetCombos();
        StopBreaking();
        Player.CancelBladeSwing();
        _strikeCell = null;
        _splitCell = null;
    }

    internal void UpdateBlockBreaking(double deltaTime, bool isHolding)
    {
        if (!IsPlaying) return;
        // A downed player lands nothing: a swing already in flight (or buffered) is abandoned, not just new presses
        if (Camera.IsDead)
        {
            ResetCombos();
            StopBreaking();
            _strikeCell = null;
            _attackWasPressed = false;
            return;
        }
        // A raised guard holds the weapon across the body: it cuts short the swing in flight (and any swing buffered
        // behind it, which would otherwise play over the guard), and nothing swings or mines until it comes down
        if (Camera.Guard?.IsRaised == true)
        {
            isHolding = false;
            ResetCombos();
            Player.CancelBladeSwing();
        }
        var justPressed = isHolding && !_attackWasPressed;
        _attackWasPressed = isHolding;
        if (justPressed || !isHolding) _holdFights = null;
        _workCooldown = MathF.Max(0f, _workCooldown - (float)deltaTime);
        _stumpCooldown = MathF.Max(0f, _stumpCooldown - (float)deltaTime);
        Rails.Tick((float)deltaTime);
        UpdateSplit((float)deltaTime);
        UpdateStrike((float)deltaTime);
        // A button still held after a split is spent: it must not go on to mine the stump the log stood on
        if (_awaitRelease)
        {
            if (isHolding)
            {
                StopBreaking();
                return;
            }
            _awaitRelease = false;
        }

        var held = HeldItem();
        var player = LocalPlayer.LocalContext();

        // A cart nearer than the block and the track takes a fresh press, whatever is in hand
        if (justPressed && StrikeCart(player))
        {
            StopBreaking();
            _awaitRelease = true;
            return;
        }

        // A work station's tool (a hammer on an anvil, a knife on a fleshing beam, an empty hand on a potter's table) works
        // the recipe on it instead of mining the station. It goes before the blades: a knife or a dagger is a blade too, and its slice would
        // otherwise claim every click on the beam
        if (_hasSelectedBlock && Mining.IsStationTool(held, BlockType.ById[Edits.BlockIdAt(_selectedBlockPosition)]?.WorkStation))
        {
            ResetCombos();
            StopBreaking();
            if (!isHolding)
            {
                _creativeBreakTimer = float.PositiveInfinity;
                return;
            }
            Camera.NotifyPlayerAction();
            UpdateWorkStationHit(held);
            return;
        }

        // A blade owns the left-click outright: every press swings it (and buffers the next swing
        // while one plays), so it never mines.
        if (held is { Attack: AttackPattern.Slice })
        {
            Camera.NotifyPlayerAction();
            UpdateSlice(justPressed, player);
            StopBreaking();
            return;
        }
        if (held is { Attack: AttackPattern.Sword })
        {
            Camera.NotifyPlayerAction();
            UpdateSword(justPressed, isHolding, (float)deltaTime, player);
            StopBreaking();
            return;
        }

        // A scythe owns the left click too: its one slow swing, whose harvest is cut when it is over. It never mines.
        if (held is { Attack: AttackPattern.Scythe })
        {
            Camera.NotifyPlayerAction();
            UpdateScythe(isHolding, player);
            StopBreaking();
            return;
        }

        // Switching away from a blade abandons any in-flight combo; its animation still finishes,
        // it just no longer lands a hit.
        ResetCombos();

        _punchTimer += (float)deltaTime;
        if (!isHolding)
        {
            StopBreaking();
            _creativeBreakTimer = float.PositiveInfinity;
            return;
        }

        // Orbit mode turns the body toward the aim while the action fires at once.
        Camera.NotifyPlayerAction();

        // Attack-first: while a mob is in the punch cone it owns the swing, so no block is
        // mined through it (including while the punch itself is on cooldown), unless this hold mines already.
        if (UpdatePunch(player))
        {
            StopBreaking();
            return;
        }

        // Track nearer than the block is mined before it; the button has to come up after a section broke, or the hold
        // would go straight on into the ground it lay on
        if (Rails.Update(player, out var railsBroke))
        {
            _holdFights ??= false;
            // StopBreaking would give the rails up too, so only a block's break ends here
            RaiseBreakAbort();
            _isBreaking = false;
            _awaitRelease = railsBroke;
            return;
        }

        if (!_hasSelectedBlock)
        {
            StopBreaking();
            return;
        }

        // A bucket makes water selectable; left-clicking it must still do nothing, since
        // RemoveBlock refuses fluids anyway (and water's hardness of 0 would pop instantly)
        if (BlockType.IsFluid(Edits.BlockIdAt(_selectedBlockPosition)))
        {
            StopBreaking();
            return;
        }

        // A log standing on a stump takes the blow (it wobbles) instead of the stump being mined
        if (_world.Stumps.LogAt((int)_selectedBlockPosition.X, (int)_selectedBlockPosition.Y, (int)_selectedBlockPosition.Z) != null)
        {
            StopBreaking();
            UpdateStumpHit();
            return;
        }

        _holdFights ??= false;
        if (Camera.IsCreative)
        {
            StopBreaking();
            // The press breaks at once; holding repeats only after a delay, so a tap never
            // takes the block behind the target too (this also keeps a client under the edit rate)
            _creativeBreakTimer += (float)deltaTime;
            if (_creativeBreakTimer < PlayerConfig.CreativeBreakRepeatSeconds)
                return;
            _creativeBreakTimer = 0f;
            var creativeTarget = Edits.BlockIdAt(_selectedBlockPosition);
            LocalPlayer.PunchSwing();
            PlayHitSfx(creativeTarget, _selectedBlockPosition);
            // Creative swings at an unbreakable block like at any other, but it never breaks
            if (!_chunkManager.IsUnbreakableAt(creativeTarget, (int)_selectedBlockPosition.X, (int)_selectedBlockPosition.Y,
                    (int)_selectedBlockPosition.Z))
                BreakMined(_selectedBlockPosition, player);
            return;
        }

        var heldId = Inventory.SelectedBlockId;

        // A new target or a different held item restarts the break: the gate, damage and pace
        // all belong to that pairing, so carrying progress over would apply the wrong numbers
        if (!_isBreaking || _selectedBlockPosition != _breakingBlockPosition || heldId != _breakingHeldId)
        {
            // The break left behind ends on the server too, keeping what it dealt
            RaiseBreakAbort();
            _isBreaking = true;
            _breakFace = SideFaceOf(_selectedFaceNormal);
            _breakingBlockPosition = _selectedBlockPosition;
            _breakingBlockId = Edits.BlockIdAt(_selectedBlockPosition);
            _breakingHeldId = heldId;
            // Tree wood's hardness follows its thickness, which lives in the state byte
            _breakState = _chunkManager.GetStateGlobal(
                (int)_selectedBlockPosition.X, (int)_selectedBlockPosition.Y, (int)_selectedBlockPosition.Z);
            _breakHardness = Mining.HardnessOf(_breakingBlockId, _breakState);
            _breakAllowed = Mining.CanMine(_breakingBlockId, held, _breakState)
                            && !_chunkManager.IsUnbreakableAt(_breakingBlockId, (int)_breakingBlockPosition.X,
                                (int)_breakingBlockPosition.Y, (int)_breakingBlockPosition.Z);
            _breakRow = ChopRow.Beside(_chunkManager, (int)_selectedBlockPosition.X, (int)_selectedBlockPosition.Y,
                (int)_selectedBlockPosition.Z, _breakingBlockId, _breakState,
                ChopRow.FaceOf(_selectedFaceNormal, _selectedAimDirection));
            _breakPower = Mining.BlockDamage(held, _breakingBlockId, Inventory.Equipment.HandBlockBonus) / (_breakRow.Count + 1);
            _breakHitSeconds = Mining.BlockHitGapSeconds(held, _breakingBlockId,
                (Camera.Effects?.AttackFactor ?? 1f) * Inventory.Equipment.Stats.MiningFactor);
            // The block still carries what it took lately (a natural tree's wood, whatever it ever took), from anyone; a
            // connected client's comes from the server, which counts its own break on from the same damage (BreakProgress)
            _breakNatural = MinedDamage.IsNaturalWood(_breakingBlockId, _breakState);
            _breakDamage = MinedDamage.Of(_chunkManager, (int)_selectedBlockPosition.X, (int)_selectedBlockPosition.Y,
                (int)_selectedBlockPosition.Z, _breakingBlockId, _breakState);
            // Seed the timer with the time since the last swing, up to a whole interval: after a pause the
            // loop below lands the first hit this frame (a tap counts as one hit), but a press right after
            // a swing waits out what is left of the pace instead of restarting it.
            _hitTimer = MathF.Min(_breakHitSeconds, _punchTimer);
            _popElapsed = BlockPopSeconds;
            // A connected client: the server starts its own count of this break here, and judges
            // the completion against it (BreakProgress)
            _world.RaiseIntent(WorldIntent.BreakStart(Camera.AimEye, _selectedAimDirection, _breakingBlockPosition));
        }

        // Zero hardness covers two cases: a real block of hardness 0 (pebbles) pops on first
        // contact with no hold-to-mine, while air or an unloaded chunk has nothing to mine
        // at all - the id being a registered block is what tells them apart. A refused tool
        // whiffs instead of popping the block.
        if (_breakHardness <= 0f)
        {
            if (BlockType.ById[_breakingBlockId] != null)
            {
                LocalPlayer.PunchSwing();
                PlayHitSfx(_breakingBlockId, _breakingBlockPosition);
                if (_breakAllowed)
                    BreakMined(_selectedBlockPosition, player);
                else
                    _hitMarker.Show();
            }
            StopBreaking();
            return;
        }

        _hitTimer += (float)deltaTime;
        _popElapsed += (float)deltaTime;

        // An axe winds up ahead of the hit: its chop starts early enough that the blade reaches the block
        // as the hit lands (the first hit of a break lands at once, so it chops a beat late)
        if (_breakAllowed && !_chopStarted && Mining.IsAxe(held) && _hitTimer < _breakHitSeconds)
        {
            var chopSeconds = LocalPlayer.AxeChopSeconds(_breakHitSeconds);
            var lead = chopSeconds * PlayerModel.SwordImpactProgress(SwordSwing.AxeChop);
            if (_hitTimer >= _breakHitSeconds - lead)
            {
                Player.StartAxeChop(chopSeconds);
                _chopStarted = true;
            }
        }

        // A long frame can carry more than one hit; the leftover time rolls into the next
        while (_hitTimer >= _breakHitSeconds)
        {
            _hitTimer -= _breakHitSeconds;
            _punchTimer = _hitTimer;
            LocalPlayer.PunchSwing(_chopStarted);
            _chopStarted = false;
            PlayHitSfx(_breakingBlockId, _breakingBlockPosition);

            // Start the pop from where the hit actually landed inside this frame, not from
            // the frame boundary, so the animation stays in step with the hit rhythm
            _popElapsed = _hitTimer;

            // A refused tool still swings and sounds, but deals nothing: no damage, no debris
            // and no progress, so the block can never come down that way
            if (!_breakAllowed)
            {
                // The red X: this tool cannot mine the block
                _hitMarker.Show();
                continue;
            }

            _breakDamage += _breakPower;

            var breaks = _breakDamage >= _breakHardness;
            if (!breaks)
            {
                if (BlockType.IsTreeWood(_breakingBlockId)) ShudderCanopy(_breakingBlockPosition);
                KeepDamage();
            }
            var kick = BreakKick.Strength(_breakHardness, breaks);
            if (kick > 0f) Camera.AddHitKick(Vector3.Zero, kick);

            if (!breaks)
            {
                _debris.Burst(_breakingBlockPosition, _breakingBlockId, ParticleConfig.BlockDebrisPerHit,
                    columns: _chunkManager.ColumnSource);
                continue;
            }

            BreakMined(_breakingBlockPosition, player);
            StopBreaking();
            return;
        }
    }

    // Glowing sparks thrown off the work lying on the station at the cell, more of them on the blow that finishes it:
    // a spread of orange ones and half as many small, faster, pale-hot ones from the middle
    private void ForgeSparks(Vector3 cell, ushort stationId, bool finishes)
    {
        var surface = BlockType.ById[stationId]?.WorkStation?.SurfaceY ?? 1f;
        var at = cell + new Vector3(0.5f, surface + ParticleConfig.ForgeSparkLift, 0.5f);
        var count = finishes ? ParticleConfig.ForgeSparksOnFinish : ParticleConfig.ForgeSparksPerHit;
        _debris.Spark(at, ParticleConfig.ForgeSparkColor, ParticleConfig.ForgeSparkRadius, count,
            ParticleConfig.ForgeSparkSpeed, ParticleConfig.ForgeSparkSize);
        _debris.Spark(at, ParticleConfig.ForgeSparkHotColor, ParticleConfig.ForgeSparkRadius * 0.5f, count / 2,
            ParticleConfig.ForgeSparkSpeed * 1.5f, ParticleConfig.ForgeSparkSize * 0.6f);
    }

    // Seconds until the next tool hit on a work station may land: the tool's own gap, counted down whether or not the button is
    // held, so releasing and pressing again never skips it
    private float _workCooldown;

    /// <summary>
    /// One tool hit on the aimed work station, while the button is held: the first lands at once, the next after the
    /// tool's own gap (<see cref="Mining.HitGapSeconds(Item, float)"/>, a smithing hammer's is a couple of seconds, so
    /// there is no spamming). A hit with no recipe to work on the station does nothing. A connected client only predicts
    /// it (the swing, sound and chips, from the station it mirrors) and raises <see cref="NetIntentKind.Hammer"/>; the
    /// server judges the gap itself and its snapshot carries the result.
    /// </summary>
    private void UpdateWorkStationHit(Item? held)
    {
        if (_strikeCell != null) return;

        var cell = _selectedBlockPosition;
        if (Mining.IsHammer(held))
        {
            // A hammer winds up ahead of the hit: its blow starts early enough to come down as the gap runs out
            // (the first one a wind-up after the press), and only over a station with a recipe to work
            var seconds = MathF.Min(BloomeryConfig.HammerSwingSeconds, WorkGapSeconds(held));
            var lead = seconds * PlayerModel.SwordImpactProgress(SwordSwing.HammerStrike);
            if (_workCooldown > lead) return;
            _world.Interactions.TryTrackWorkStationAt(cell, out _);
            if (_world.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z) is not { Workable: not null })
                return;
            _strikeCell = cell;
            _strikeImpactIn = lead;
            Camera.NotifyPlayerAction();
            Player.StartHammerStrike(seconds);
            Camera.PunchFov(-1.2f);
            return;
        }

        if (_workCooldown > 0f || !LandWorkStationHit(held, cell)) return;
        LocalPlayer.PunchSwing();
    }

    /// <summary>
    /// Runs the hammer blow started by <see cref="UpdateWorkStationHit"/> to its hit, whether or not the button is still
    /// held: when the hammer comes down (and the hit gap has run out) the hit lands and the swing holds on the work for
    /// a beat. A blow whose aim left the station meanwhile, or whose station is gone, comes down on nothing.
    /// </summary>
    private void UpdateStrike(float deltaTime)
    {
        if (_strikeCell is not { } cell) return;
        _strikeImpactIn -= deltaTime;
        if (_strikeImpactIn > 0f || _workCooldown > 0f) return;
        _strikeCell = null;

        var held = HeldItem();
        if (!_hasSelectedBlock || _selectedBlockPosition != cell
            || !Mining.IsStationTool(held, BlockType.ById[Edits.BlockIdAt(cell)]?.WorkStation))
            return;
        if (LandWorkStationHit(held, cell))
            Player.HitStop(SwingHitStop.SecondsFor(1f));
    }

    // The held tool's gap between two hits on a work station, with the player's attack and mining factors
    private float WorkGapSeconds(Item? held) =>
        Mining.HitGapSeconds(held, (Camera.Effects?.AttackFactor ?? 1f) * Inventory.Equipment.Stats.MiningFactor);

    // The station the hammer blow in flight is aimed at (null when none) and the seconds until it comes down
    private Vector3? _strikeCell;
    private float _strikeImpactIn;

    // Lands one tool hit on the work station at the cell and starts the tool's gap: the station counts it (a connected
    // client only predicts it from its mirror and raises the intent), with the knock, the chips and the view kick.
    // A hammer strikes sparks off the work instead of chipping the station. False when the station refuses it.
    private bool LandWorkStationHit(Item? held, Vector3 cell)
    {
        var gap = WorkGapSeconds(held);
        // Read before the hit counts: the last hit of a recipe clears the pick
        var worked = _world.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z);
        var finishes = worked?.Workable is { } recipe && worked.Hits + 1 >= recipe.Hits;
        if (_clientMode)
        {
            _world.Interactions.TryTrackWorkStationAt(cell, out _);
            if (_world.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z) is not { Workable: not null })
                return false;
        }
        else if (_world.WorkStationHitFor(cell, gap, 0f, LocalPlayer.LocalContext().Quests).Kind == WorkHitKind.Refused)
        {
            return false;
        }

        _workCooldown = gap;
        Camera.NotifyPlayerAction();
        var stationId = Edits.BlockIdAt(cell);
        PlayHitSfx(stationId, cell);
        if (Mining.IsHammer(held))
            ForgeSparks(cell, stationId, finishes);
        else
            _debris.Burst(cell, stationId, ParticleConfig.BlockDebrisPerHit, columns: _chunkManager.ColumnSource);
        Camera.AddHitKick(Vector3.Zero, BreakKick.Strength(finishes ? WorkKickHardness * 2f : WorkKickHardness, false));
        _world.RaiseIntent(WorldIntent.Hammer(Camera.AimEye, _selectedAimDirection, cell));
        return true;
    }

    /// <summary>
    /// A blow on the log standing on the aimed stump. An axe starts the slow overhead split swing (see
    /// <see cref="UpdateSplit"/>, which lands it); anything else wobbles the log at
    /// <see cref="StumpConfig.HitGapSeconds"/> pace: the swing, the knock and chips of the log it hits, then the wobble
    /// itself (the server's, through <see cref="NetIntentKind.StumpHit"/>, on a connected client).
    /// </summary>
    private void UpdateStumpHit()
    {
        if (_stumpCooldown > 0f || _splitCell != null) return;

        var cell = _selectedBlockPosition;
        var (x, y, z) = cell.BlockCell();
        if (_world.Stumps.LogAt(x, y, z) is not { } log) return;
        Camera.NotifyPlayerAction();

        if (Mining.IsAxe(HeldItem()) && BlockType.ById[log.LogId]?.SplitLoot != null)
        {
            _splitCell = cell;
            _splitImpactIn = StumpConfig.SplitSwingSeconds * PlayerModel.SwordImpactProgress(SwordSwing.AxeSplit);
            _stumpCooldown = StumpConfig.SplitSwingSeconds;
            Player.StartAxeSplit();
            Camera.PunchFov(-1.2f);
            return;
        }

        _stumpCooldown = StumpConfig.HitGapSeconds;
        LocalPlayer.PunchSwing();
        PlayHitSfx(log.LogId, cell);
        _debris.Burst(cell, log.LogId, ParticleConfig.BlockDebrisPerHit, columns: _chunkManager.ColumnSource);
        _world.StumpHitFor(cell, split: false);
        _world.RaiseIntent(WorldIntent.StumpHit(Camera.AimEye, _selectedAimDirection, cell));
    }

    /// <summary>
    /// Runs the split swing started by <see cref="UpdateStumpHit"/> to its blow, whether or not the button is still held:
    /// when the axe comes down the log splits (in singleplayer; a connected client sends the blow as a
    /// <see cref="NetIntentKind.StumpHit"/> and the server splits it), wood chips burst from the stump, the view kicks, and
    /// the planks thrown out are the server's drops. A log already gone by then (lifted off, split by someone else) is just
    /// a swing at the stump.
    /// </summary>
    private void UpdateSplit(float deltaTime)
    {
        if (_splitCell is not { } cell) return;
        _splitImpactIn -= deltaTime;
        if (_splitImpactIn > 0f) return;
        _splitCell = null;

        var (x, y, z) = cell.BlockCell();
        if (_world.Stumps.LogAt(x, y, z) is not { } log) return;

        PlayHitSfx(log.LogId, cell);
        // Only the blow that finishes the split bursts the whole log; the ones before it chip it
        var finishes = log.SplitHits + 1 >= (BlockType.ById[log.LogId]?.SplitHits ?? 1);
        _debris.Burst(cell, log.LogId, finishes ? ParticleConfig.StumpSplitDebris : ParticleConfig.BlockDebrisPerHit,
            columns: _chunkManager.ColumnSource);
        Camera.AddHitKick(Vector3.Zero, BreakKick.Strength(finishes ? SplitKickHardness : SplitKickHardness / 2f, false));
        _world.StumpHitFor(cell, split: true);
        _awaitRelease = finishes;
        _world.RaiseIntent(WorldIntent.StumpHit(Camera.AimEye, _selectedAimDirection, cell));
    }

    // The hardness the camera kick of a split is sized as: a heavy blow, like felling a trunk
    private const float SplitKickHardness = 12f;

    // The stump the split swing in flight is aimed at (null when none) and the seconds until its blow lands
    private Vector3? _splitCell;
    private float _splitImpactIn;

    /// <summary>
    /// Whether a wound-up blow (an axe's split swing, a hammer's strike) is in flight. The hotbar selection is locked
    /// meanwhile, so the tool cannot be swapped out mid-swing (the blow would land with another item in hand).
    /// </summary>
    internal bool IsBlowInFlight => _splitCell != null || _strikeCell != null || _reap.InFlight;
    private bool _awaitRelease;

    private float _stumpCooldown;

    // The hardness the camera kick of a work station blow is sized as: a solid knock, like mining stone
    private const float WorkKickHardness = 5f;

    /// <summary>
    /// Breaks a block the local player's mining finished. On a connected client the break is only
    /// a prediction: the completion goes out as an intent, and the server breaks the block only
    /// when its own count of the hits got there too.
    /// </summary>
    private void BreakMined(Vector3 cell, PlayerContext player)
    {
        // Mining a block discovers it (the look label's "Unknown"), whether or not its drop is picked up
        var mined = Edits.BlockIdAt(cell);
        using var remeshBatch = _chunkManager.BatchRemesh();
        // The rest of a trunk's row comes down with it; a client's comes from the server, which judges it
        if (!_clientMode) ChopRow.TakeDown(_world, player, _breakRow, cell, BiteFace);
        Edits.RemoveBlock(cell, player);
        RemeshRow();
        // A felled trunk's root stays behind as its stump, so the cell need not end as air, only as something else
        if (Edits.BlockIdAt(cell) != mined)
        {
            player.Inventory.MarkKnown(mined);
            // Only the mined cell counts, never the torches and pebbles it was holding up
            player.Quests?.OnBroke(mined);
        }
        _world.RaiseIntent(WorldIntent.BreakComplete(Camera.AimEye, _selectedAimDirection, cell));
        // Completed, so the StopBreaking that follows sends no abort
        _isBreaking = false;
    }

    // A connected client tells the server a break it started ended short of breaking, with the damage it dealt in
    // all: the server stops showing the swing and keeps the block's damage (BreakProgress.Abort)
    private void RaiseBreakAbort()
    {
        if (_isBreaking)
            _world.RaiseIntent(WorldIntent.BreakAbort(Camera.AimEye, _selectedAimDirection, _breakingBlockPosition, _breakDamage));
    }

    // The engine side face (0 -Z, 1 +Z, 2 -X, 3 +X) a horizontal normal points out of, or -1 for a vertical one
    internal static int SideFaceOf(Vector3 normal)
    {
        if (normal.Z < -0.5f) return 0;
        if (normal.Z > 0.5f) return 1;
        if (normal.X < -0.5f) return 2;
        return normal.X > 0.5f ? 3 : -1;
    }

    /// <summary>
    /// Keeps the damage so far on the block being mined (<see cref="MinedDamage"/>), so letting go does not undo it, and
    /// remeshes its chunk when the slit in a natural trunk's face got deeper. The bite is on the side face the first hit
    /// landed on; a hit on a top or bottom face shows none. The rest of a wide trunk's row takes the same hit.
    /// </summary>
    private void KeepDamage()
    {
        var cell = _breakingBlockPosition;
        var deeper = MinedDamage.Keep(_chunkManager, (int)cell.X, (int)cell.Y, (int)cell.Z, _breakingBlockId, _breakState,
            _breakDamage, BiteFace);
        deeper |= ChopRow.Deal(_chunkManager, _breakRow, _breakingBlockId, _breakPower, BiteFace);
        if (!deeper) return;
        using var batch = _chunkManager.BatchRemesh();
        _chunkManager.ImmediateRemesh(VoxelCoords.ChunkPosOf(cell));
        RemeshRow();
    }

    // Every chunk of the row: a cut is walled off where the one beside it, maybe a chunk over, is shallower
    private void RemeshRow()
    {
        foreach (var (x, y, z) in _breakRow)
            _chunkManager.ImmediateRemesh(VoxelCoords.ChunkPosOf(new Vector3(x, y, z)));
    }

    private int BiteFace => _breakFace < 0 ? WoodDamage.NoFace : _breakFace;

    /// <summary>Adds another player's hit of <paramref name="damage"/> on <paramref name="cell"/> to the break in progress,
    /// handing back what the block has taken in all; false when the local player is not mining that cell. The block still
    /// waits for this player's own next hit (or the other's) to come down.</summary>
    internal bool TryAddSharedHit(Vector3 cell, float damage, out float total)
    {
        total = 0f;
        if (!_isBreaking || cell != _breakingBlockPosition || _breakHardness <= 0f) return false;
        _breakDamage = MathF.Min(_breakDamage + damage, MathF.BitDecrement(_breakHardness));
        total = _breakDamage;
        return true;
    }

    /// <summary>A hit on tree wood shakes some of the canopy above and around it loose.</summary>
    private void ShudderCanopy(Vector3 woodCell) =>
        TreeShudder.ShakeCanopy(woodCell, _chunkManager, _leaves, _shudderCells, _shudderLeaves);

    private void StopBreaking()
    {
        RaiseBreakAbort();
        Rails.Stop();
        _isBreaking = false;
        _breakNatural = false;
        _breakRow = [];
        _chopStarted = false;
        _breakDamage = 0f;
        _breakHardness = 0f;
        _breakAllowed = false;
        _breakHitSeconds = Mining.DefaultBlockHitGapMs / 1000f;
        _hitTimer = 0f;
        _popElapsed = BlockPopSeconds;
    }

    /// <summary>The item in hand, or null when the selected slot holds nothing.</summary>
    private Item? HeldItem() => HeldItem(Inventory);

    // The damage multiplier of the gear a player wears (1 when nothing changes it)
    private static float GearDamage(Inventory inventory) => inventory.Equipment.Stats.DamageFactor;

    // The bone shrapnel a landed strike with this item sprays for the striker's worn gear
    private static ShrapnelProfile ShrapnelFor(Item? held, PlayerHealth? striker) =>
        ShrapnelProfile.Resolve(held, striker?.Gear?.Has(GearAbility.BoneShrapnel) == true);

    /// <summary>The item in <paramref name="inventory"/>'s selected slot, or null when it holds nothing.</summary>
    private static Item? HeldItem(Inventory inventory) => inventory.HeldItem;

    /// <summary>
    /// The punch half of the left-click action. While a mob sits in the forward cone the
    /// swing belongs to it: once the held item's pace has elapsed the nearest one takes
    /// <c>entityDamage</c> and a knockback shove. Returns true when a mob owns the swing (the
    /// caller must not mine). A hold that began on a block passes every mob by (<see cref="_holdFights"/>): a fresh press
    /// strikes them. With the cone clear the timer keeps running, so the first mob to
    /// enter is punched at once; and when there is no block targeted either, the fist still
    /// swings on the same pace, so left-clicking the sky plays the animation. A connected client
    /// never damages a mob itself: it sends the punch, and the server lands it on its own mobs.
    /// </summary>
    private bool UpdatePunch(PlayerContext player)
    {
        var held = HeldItem();
        _punchGap = Mining.PunchGapSeconds(held, Camera.Effects?.AttackFactor ?? 1f,
            player.Inventory.Equipment.Stats.AttackSpeedFactor);

        if (_holdFights != false && TryFindPunchTarget(player.Eye, player.ViewDirection, out var target))
        {
            _holdFights = true;
            if (_punchTimer < _punchGap)
                return true;

            _punchTimer = 0f;
            var weight = LocalPlayer.PunchSwing();
            if (_clientMode)
            {
                _world.RaiseIntent(WorldIntent.AttackWith(player.Eye, player.ViewDirection, NetAttackKind.Punch));
                // The predicted connect sparks too, like the hit-stop's freeze below
                Strikes.SpawnHitSparks(target, player.Eye);
            }
            else
            {
                var fists = player.Inventory.Equipment.BareFists;
                Strikes.StrikeMob(target, Combat.PunchDamage(held, GearDamage(player.Inventory), fists), player.Eye,
                    player.Health, shrapnel: ShrapnelFor(held, player.Health), blow: MobBlow.Melee, fists: fists);
            }
            // The punch connected, so the swing holds at full extension for a beat (cosmetic: the
            // punch timer above keeps the pace). A client only predicts the connect - a mob was in
            // the cone with a clear line when the swing landed - since the server's verdict comes
            // back far too late for a freeze that has to start with the swing.
            Player.HitStop(SwingHitStop.SecondsFor(weight));
            _hitMarker.Show();
            return true;
        }

        if (_hasSelectedBlock || !(_punchTimer >= _punchGap)) return false;
        _punchTimer = 0f;
        LocalPlayer.PunchSwing();

        return false;
    }

    // A left-click on a cart (Railway.RailClicks.TryStrike): the swing plays, and a client tells the server
    private bool StrikeCart(PlayerContext player)
    {
        if (!_world.Railway.Clicks.TryStrike(player, World.InteractionReach, out var cartId)) return false;
        Camera.NotifyPlayerAction();
        LocalPlayer.PunchSwing();
        if (_clientMode)
            _world.RaiseIntent(WorldIntent.CartStrike(player.Eye, player.ViewDirection, cartId));
        return true;
    }

    // The punch's target from the head along the aim (Combat.NearestPunchTarget), or false when none is in reach
    private bool TryFindPunchTarget(Vector3 origin, Vector3 direction, out Mob target)
    {
        target = Combat.NearestPunchTarget(_mobs, origin, direction, _chunkManager)!;
        return target != null;
    }

    /// <summary>
    /// Advances the blade's two-phase combo against the player's clicks. A fresh press starts a
    /// right-to-left swing; a press while one plays buffers the left-to-right return, which
    /// starts (at half power) once the current swing finishes. Damage lands once per swing at
    /// the impact frame (<see cref="PlayerModel.SliceImpactProgress"/>), so targets must still be
    /// in the hemisphere then; a connected client sends the swing to the server instead of
    /// striking anything itself. The swing animation itself lives in <see cref="PlayerModel"/>.
    /// </summary>
    private void UpdateSlice(bool justPressed, PlayerContext player)
    {
        if (justPressed && _sliceCombo.Press())
        {
            Player.StartSlice(_sliceCombo.Direction, Combat.SliceSeconds(HeldItem()));
            _world.Sounds.Play(SfxLibrary.SwooshGroup);
            _sliceImpactDone = false;
        }

        if (!_sliceCombo.Active)
            return;

        if (!_sliceImpactDone && Player.SliceProgress >= PlayerModel.SliceImpactProgress)
        {
            _sliceImpactDone = true;
            var returnSwing = _sliceCombo.ReturnSwing;
            LandSwing(player, returnSwing ? NetAttackKind.SliceReturn : NetAttackKind.Slice,
                Combat.SliceDamage(HeldItem(), returnSwing, GearDamage(player.Inventory)), Combat.SliceTargets, cone: false,
                MobConfig.SlimePunchShoveSpeed, hitStopWeight: 0f);
        }

        if (Player.IsSlicing)
            return;

        if (!_sliceCombo.Advance()) return;
        Player.StartSlice(_sliceCombo.Direction, Combat.SliceSeconds(HeldItem()));
        _world.Sounds.Play(SfxLibrary.SwooshGroup);
        _sliceImpactDone = false;
    }

    /// <summary>
    /// Advances the sword's chain against the player's clicks (<see cref="SwordCombo"/>): a press
    /// starts the cut, or the next swing of the chain while the window after the last one is open; a
    /// press while a swing plays buffers the next. Damage lands once per swing at its impact frame
    /// (<see cref="PlayerModel.SwordImpactProgress"/>) with that swing's reach, power and shove
    /// (<see cref="SwordSwings"/>); a connected client sends the swing to the server instead of
    /// striking anything itself. The swing animation lives in <see cref="PlayerModel"/>.
    /// </summary>
    private void UpdateSword(bool justPressed, bool isHolding, float deltaTime, PlayerContext player)
    {
        _swordCombo.Update(deltaTime);
        if (justPressed && (_swordCombo.Active || HeldItem()?.Heavy == null) && _swordCombo.Press())
        {
            Player.StartSword(_swordCombo.Swing);
            _world.Sounds.Play(SfxLibrary.SwooshGroup);
            _swordImpactDone = false;
        }
        UpdateHeavyCharge(justPressed && !_swordCombo.Active, isHolding, deltaTime, player);

        if (!_swordCombo.Active)
            return;

        var swing = _swordCombo.Swing;
        if (!_swordImpactDone && Player.SwordProgress >= PlayerModel.SwordImpactProgress(swing))
        {
            _swordImpactDone = true;
            LandSwing(player, NetAttacks.OfSword(swing), Combat.SwordDamage(HeldItem(), swing, GearDamage(player.Inventory)),
                SwordSwings.MaxTargets(swing), SwordSwings.IsCone(swing),
                MobConfig.SlimePunchShoveSpeed * SwordSwings.ShoveFactor(swing), SwordSwings.HitStopWeight(swing));
        }

        if (Player.IsSwordSwinging)
            return;

        if (!_swordCombo.Advance()) return;
        Player.StartSword(_swordCombo.Swing);
        _world.Sounds.Play(SfxLibrary.SwooshGroup);
        _swordImpactDone = false;
    }

    /// <summary>
    /// A blade with a heavy attack tells a tap from a hold while the chain is idle (<see cref="HeavyCharge"/>): a tap
    /// swings the chain as an ordinary press would; a hold raises the blade (slowing the walk) while the player can pay
    /// the blow, and a release once it has charged brings the heavy blow down, paid from stamina, while an early release
    /// lowers it and swings the chain instead.
    /// </summary>
    private void UpdateHeavyCharge(bool idlePress, bool isHolding, float deltaTime, PlayerContext player)
    {
        var heavy = HeldItem()?.Heavy;
        if (heavy == null)
        {
            DropHeavyCharge();
            return;
        }
        var stamina = Camera.Stamina;
        var free = Camera.IsCreative || Camera.IsFlying;
        var canAfford = free || stamina == null || stamina.Current >= heavy.StaminaCost;
        var step = _heavyCharge.Update(deltaTime, idlePress, isHolding, heavy, canAfford);
        Camera.ChargingHeavy = _heavyCharge.Charging;
        switch (step)
        {
            case HeavyChargeStep.BeginCharge:
                Player.StartSwordCharge();
                RaiseHeavyCharge(lowered: false);
                break;
            case HeavyChargeStep.Heavy when stamina?.TrySpend(heavy.StaminaCost, free) != false && _swordCombo.BeginHeavy():
                Player.ReleaseSwordCharge();
                _world.Sounds.Play(SfxLibrary.SwooshGroup);
                _swordImpactDone = false;
                break;
            case HeavyChargeStep.Heavy:
            case HeavyChargeStep.Early:
            case HeavyChargeStep.Tap:
                if (Player.IsChargingSword) RaiseHeavyCharge(lowered: true);
                Player.CancelSwordCharge();
                if (!_swordCombo.Press()) break;
                Player.StartSword(_swordCombo.Swing);
                _world.Sounds.Play(SfxLibrary.SwooshGroup);
                _swordImpactDone = false;
                break;
        }
    }

    private void DropHeavyCharge()
    {
        if (!_heavyCharge.Pending) return;
        _heavyCharge.Reset();
        Camera.ChargingHeavy = false;
        if (Player.IsChargingSword) RaiseHeavyCharge(lowered: true);
        Player.CancelSwordCharge();
    }

    // A connected client tells the server the blade went up or came down unstruck, so the others see it (cosmetic)
    private void RaiseHeavyCharge(bool lowered)
    {
        if (_clientMode)
            _world.RaiseIntent(WorldIntent.HeavyCharge(Camera.AimEye, Camera.LastAimDirection, lowered));
    }

    private void ResetCombos()
    {
        DropHeavyCharge();
        _sliceCombo.Reset();
        _sliceImpactDone = false;
        _swordCombo.Reset();
        _swordImpactDone = false;
        _reap.Cancel();
    }

    // Scythe attack (AttackPattern.Scythe): the one swing in flight
    private readonly ReapSwing _reap = new();

    /// <summary>
    /// A scythe's swing (<see cref="ReapSwing"/>, <see cref="SwordSwing.ScytheReap"/>): a press, or the button held
    /// once the last swing is over, starts the sweep; at its impact, halfway through the sweep, the mobs it reaches are
    /// struck like a sword's cut and the grass, ferns and webs round the block under the crosshair (else ahead of the
    /// feet) are reaped (<see cref="World.ReapFor"/>; a client asks the server with a
    /// <see cref="NetIntentKind.Reap"/> intent). The hotbar is locked meanwhile (<see cref="IsBlowInFlight"/>).
    /// </summary>
    private void UpdateScythe(bool isHolding, PlayerContext player)
    {
        const SwordSwing swing = SwordSwing.ScytheReap;
        switch (_reap.Update(isHolding, Player.IsSwordSwinging, Player.SwordProgress))
        {
            case ReapStep.Start:
                Player.StartSword(swing);
                _world.Sounds.Play(SfxLibrary.SwooshGroup);
                break;
            case ReapStep.Land:
                LandSwing(player, NetAttacks.OfSword(swing), Combat.SwordDamage(HeldItem(), swing, GearDamage(player.Inventory)),
                    SwordSwings.MaxTargets(swing), SwordSwings.IsCone(swing),
                    MobConfig.SlimePunchShoveSpeed * SwordSwings.ShoveFactor(swing), SwordSwings.HitStopWeight(swing));
                var center = ScytheSweep.Center(_hasSelectedBlock ? _selectedBlockPosition : null, player.Eye,
                    player.ViewDirection);
                _world.ReapFor(player, center);
                _world.RaiseIntent(WorldIntent.Reap(player.Eye, player.ViewDirection, center));
                break;
        }
    }

    /// <summary>
    /// A blade swing reached its impact frame: lands it on the mobs it reaches, or, on a connected
    /// client, sends it as <paramref name="kind"/> and predicts the connect (a mob in reach with a clear
    /// line, since the server's verdict comes back far too late for a freeze that has to start with the
    /// swing) with its hit sparks. A connecting swing holds at the impact for the hit-stop of
    /// <paramref name="hitStopWeight"/> and flashes the hit marker; it still ends on time, so the combo's
    /// next swing is never delayed.
    /// </summary>
    private void LandSwing(PlayerContext player, NetAttackKind kind, int damage, int maxTargets, bool cone,
        float shoveSpeed, float hitStopWeight)
    {
        bool connected;
        if (_clientMode)
        {
            _world.RaiseIntent(WorldIntent.AttackWith(player.Eye, player.ViewDirection, kind));
            connected = HasBladeTarget(player.Eye, player.ViewDirection, cone, HeldItem(), out var predicted);
            if (predicted != null) Strikes.SpawnHitSparks(predicted, player.Eye);
        }
        else
        {
            CutSwingBlocks(player, cone);
            connected = StrikeNearest(player.Eye, player.ViewDirection, damage, maxTargets, cone, shoveSpeed, player.Health,
                ShrapnelFor(HeldItem(), player.Health), HeldItem(), BlowOf(kind)) > 0;
        }

        if (!connected) return;
        Player.HitStop(SwingHitStop.SecondsFor(hitStopWeight));
        _hitMarker.Show();
    }

    /// <summary>
    /// Lands one slice swing from <paramref name="origin"/> along <paramref name="direction"/>
    /// with <paramref name="held"/>: the nearest two mobs inside the forward hemisphere with an
    /// unobstructed line of sight each take the swing's damage and a knockback shove. The return
    /// swing is at half power (<paramref name="returnSwing"/>). Returns how many were struck.
    /// </summary>
    private int ApplySliceDamage(Vector3 origin, Vector3 direction, Item? held, bool returnSwing, PlayerHealth? striker,
        float damageFactor = 1f) =>
        StrikeNearest(origin, direction, Combat.SliceDamage(held, returnSwing, damageFactor), Combat.SliceTargets, cone: false,
            MobConfig.SlimePunchShoveSpeed, striker, ShrapnelFor(held, striker), held, MobBlow.Melee);

    /// <summary>
    /// Lands one sword swing from <paramref name="origin"/> along <paramref name="direction"/> with
    /// <paramref name="held"/>: the nearest mobs the swing reaches (<see cref="SwordSwings"/>) with an
    /// unobstructed line of sight each take its damage and its shove. Returns how many were struck.
    /// </summary>
    private int ApplySwordDamage(Vector3 origin, Vector3 direction, Item? held, SwordSwing swing, PlayerHealth? striker,
        float damageFactor = 1f) =>
        StrikeNearest(origin, direction, Combat.SwordDamage(held, swing, damageFactor), SwordSwings.MaxTargets(swing),
            SwordSwings.IsCone(swing), MobConfig.SlimePunchShoveSpeed * SwordSwings.ShoveFactor(swing), striker,
            ShrapnelFor(held, striker), held, swing == SwordSwing.Heavy ? MobBlow.Heavy : MobBlow.Melee);

    /// <summary>
    /// Strikes the nearest <paramref name="maxTargets"/> mobs a swing from <paramref name="origin"/> along
    /// <paramref name="direction"/> reaches (the punch cone when <paramref name="cone"/>, else the forward
    /// hemisphere; see <see cref="Combat"/>) with an unobstructed line of sight: each takes
    /// <paramref name="damage"/> and a shove at <paramref name="shoveSpeed"/>, and a landed one sprays
    /// <paramref name="shrapnel"/> and takes <paramref name="weapon"/>'s on-hit effect. Returns how many were struck.
    /// </summary>
    private int StrikeNearest(Vector3 origin, Vector3 direction, int damage, int maxTargets, bool cone,
        float shoveSpeed, PlayerHealth? striker, ShrapnelProfile shrapnel, Item? weapon, MobBlow blow)
    {
        GatherReached(origin, direction, cone, Combat.ReachOf(weapon));
        var struck = Math.Min(maxTargets, _strikeScratch.Count);
        for (var i = 0; i < struck; i++)
            Strikes.StrikeMob(_strikeScratch[i].Mob, damage, origin, striker, shoveSpeed, shrapnel, weapon, blow);
        return struck;
    }

    /// <summary>A blade swing breaks every <see cref="BlockType.CutBySwings"/> block it reaches (<see cref="Combat.SwingCells"/>,
    /// as far as the held weapon reaches) with a clear line from the eye (the cell itself never in the way), through the
    /// full break path (an egg sac hatches, a cobweb drops its silk, a pot spills its loot). The authoritative world
    /// only: a client's cells come from the server.</summary>
    private void CutSwingBlocks(PlayerContext player, bool cone)
    {
        if (_clientMode) return;
        // Every cell the blade cuts meshes its chunk once at the end, like a scythe's harvest
        using var remeshBatch = _chunkManager.BatchRemesh();
        foreach (var cell in Combat.SwingCells(player.Eye, player.ViewDirection, cone, Combat.ReachOf(HeldItem(player.Inventory))))
        {
            if (BlockType.ById[Edits.BlockIdAt(cell)] is not { CutBySwings: true }) continue;
            if (!BlockRaycaster.ClearLineToCell(player.Eye, cell, _chunkManager)) continue;
            _world.BreakBlockFor(player, cell, predicted: false);
        }
    }

    // What a swing is to a mob's guard: the heavy blow breaks it, every other swing is an ordinary melee blow
    private static MobBlow BlowOf(NetAttackKind kind) => kind == NetAttackKind.SwordHeavy ? MobBlow.Heavy : MobBlow.Melee;

    /// <summary>Whether a blade swing from <paramref name="origin"/> along <paramref name="direction"/> would
    /// strike anything: some mob it reaches (the punch cone when <paramref name="cone"/>, else the forward
    /// hemisphere, as far as <paramref name="weapon"/> reaches) with a clear line of sight. <paramref name="nearest"/> is the nearest such mob (null when
    /// nothing would be struck), which a client's predicted hit-sparks land on.</summary>
    private bool HasBladeTarget(Vector3 origin, Vector3 direction, bool cone, Item? weapon, out Mob? nearest)
    {
        GatherReached(origin, direction, cone, Combat.ReachOf(weapon));
        nearest = _strikeScratch.Count > 0 ? _strikeScratch[0].Mob : null;
        return nearest != null;
    }

    // Fills the scratch list with every mob the swing reaches (within reach) with a clear line of sight, nearest first.
    private void GatherReached(Vector3 origin, Vector3 direction, bool cone, float reach)
    {
        _strikeScratch.Clear();
        foreach (var mob in _mobs)
        {
            if (mob.AimPointFrom(origin) is not { } aim) continue;
            var reached = cone
                ? Combat.InPunchCone(origin, direction, aim, out var distance, reach)
                : Combat.InFrontHemisphere(origin, direction, aim, out distance, reach);
            if (!reached) continue;
            if (BlockRaycaster.SegmentHitsBlock(origin, aim, _chunkManager))
                continue;
            _strikeScratch.Add((distance, mob));
        }
        _strikeScratch.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
    }

    // One hit, one sound, from the block's cell (SfxLibrary.HitGroupOf)
    private void PlayHitSfx(ushort blockId, Vector3 cell) =>
        _world.Sounds.PlayAt(SfxLibrary.HitGroupOf(blockId), cell + new Vector3(0.5f));
}
