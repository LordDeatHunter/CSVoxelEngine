using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Quests;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Guard;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Player.Look;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Status;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Whips;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// One connected player as the server tracks it: its own <see cref="Inventory"/> (never shared with
/// another player or with the world's own), the server-owned creative and flight flags (survival by
/// default), the pose its last accepted <see cref="NetMessage.PlayerState"/> put it at (judged by
/// <see cref="MovementRules"/>, with the corrections it must ack) and when that arrived, and what
/// judging its intents needs: the <see cref="PlayerContext"/> the world runs them
/// through, the newest sequence id, the mining progress, the edit rate limiter and the attack pace.
/// The server persists it per player (<see cref="ServerPlayerSaves"/>) and the world's drop pickup
/// credits it directly (<see cref="World.ServerPlayers"/>). GL-free; main thread only, like the
/// rest of the server's state.
///
/// <para>
/// Its survival status is server-owned too, by the singleplayer rules: a <see cref="PlayerHealth"/>
/// pool (<see cref="Status"/>) billed by falls observed from its accepted states
/// (<see cref="ObserveAcceptedState"/>, through a <see cref="FallTracker"/>), by lava the body
/// stands in (<see cref="TickStatus"/>, read through <see cref="PlayerBodyProbe"/>) and by mob hits
/// (it is an <see cref="IMobTarget"/>, so the mob managers bill it directly and queue the
/// knockback for its client). A dead player stays dead, and immune, until it is
/// <see cref="Respawn"/>ed at its <see cref="RespawnEye"/>. Every change sets
/// <see cref="StatusDirty"/>, so the server knows to tell the client.
/// </para>
/// </summary>
public sealed class ServerPlayer : IMobTarget
{
    public ServerPlayer(int id, string name, Vector3 position)
    {
        Id = id;
        Name = name;
        Position = position;
        // Cached once, so the per-frame pickup loop never allocates a delegate
        CanAcceptDrop = Inventory.CanAccept;
        Context = new PlayerContext(Inventory) { Name = name, PlayerId = id, Eye = position, Health = Status, Quests = Quests };
        Inventory.AgeReached += () => InventoryChanged = true;
        Status.Spared = () => InScene;
        Status.Struck = mob => InventoryChanged |= CreatureDiscovery.Note(Inventory, mob);
    }

    /// <summary>What this player's character looks like, as its hello told; the same for the whole session.</summary>
    public PlayerLook Look { get; init; } = PlayerLook.Default;

    /// <summary>This player's quest progress, advanced by its own intents and gains; bound to <see cref="Inventory"/>
    /// in <see cref="Restore"/>, after any starter kit. <see cref="QuestLog.Changed"/> tells the server to send it.</summary>
    public QuestLog Quests { get; } = new(QuestRegistry.Book);

    /// <summary>
    /// The context every world intent of this player runs through: this player's own inventory and
    /// server-owned creative flag, and the eye and aim of the intent being applied (the last
    /// accepted pose between intents).
    /// </summary>
    public PlayerContext Context { get; }

    /// <summary>
    /// The sequence id of the newest intent (world or inventory) this player sent; an intent whose
    /// id is not above it is a replay and is refused. Inventory snapshots carry it, so the client
    /// can tell an answer to an older intent from one to its newest.
    /// </summary>
    public int LastSeq { get; private set; }

    /// <summary>This player's mining progress (see <see cref="BreakProgress"/>).</summary>
    public BreakProgress Breaking { get; } = new();

    /// <summary>The player's hold of the Codex Arcana on a thing, timed on the server's clock (<see cref="BookScanReplay"/>).</summary>
    public Magic.Book.ScanProgress Scanning { get; } = new();

    /// <summary>Set when the player's study must go back to it whatever it holds (a scan or a rename it asked for, so
    /// a refused prediction snaps back); a study that changed is sent anyway (<see cref="StudySentVersion"/>).</summary>
    public bool StudyDirty { get; set; }

    /// <summary>The <see cref="Magic.Arcana.ArcanaStudy.Version"/> last sent to the player's client, -1 before any.</summary>
    public int StudySentVersion { get; set; } = -1;

    /// <summary>The keys of the spells the player cast for the first time since its client was last told
    /// (<see cref="NetMessage.SpellDiscovered"/>).</summary>
    public List<string> Discoveries { get; } = [];

    /// <summary>Paces this player's edits (breaks, placements, uses and throws).</summary>
    public RateLimiter EditLimiter { get; } = new(NetworkConfig.NetEditIntentsPerSecond,
        NetworkConfig.NetEditIntentBurst);

    /// <summary>
    /// Paces this player's casts: at most one per <see cref="SpellConfig.CastCooldownSeconds"/>,
    /// less <see cref="NetworkConfig.NetCastSlackSeconds"/> of network jitter.
    /// </summary>
    public CastPacing Casting { get; } = new();

    /// <summary>The server's clock of the blade this player holds raised for a heavy blow.</summary>
    public BladeCharge BladeCharge { get; } = new();

    /// <summary>The server's clock of the whip this player winds up.</summary>
    public WhipClock Whip { get; } = new();

    private double _lastAttackAt = double.NegativeInfinity;
    // The last attack that landed, which paces the next (a sword swing waits for the one before it)
    private NetAttackKind _lastAttackKind;

    // The flags of the last creative/flight request the server refused and reported, so a stream of
    // states still carrying it (sent before the client heard back) is not answered again
    private NetPlayerFlags? _refusedRequest;

    /// <summary>
    /// Takes <paramref name="seq"/> as this player's newest intent, or refuses it (false, nothing
    /// recorded) when it is not newer than the last one: ids only ever increase.
    /// </summary>
    public bool AcceptSeq(int seq)
    {
        if (seq <= LastSeq) return false;
        LastSeq = seq;
        return true;
    }

    /// <summary>
    /// Whether an attack of <paramref name="kind"/> with <paramref name="held"/> may land at
    /// <paramref name="now"/>: the pace since the last one and after it (<see cref="AttackPacing"/>), less
    /// <paramref name="slackSeconds"/> of network jitter. An attack that may land is recorded.
    /// </summary>
    public bool TryAttack(NetAttackKind kind, Item? held, double now, double slackSeconds)
    {
        if (now - _lastAttackAt + slackSeconds < AttackPacing.MinGapSeconds(_lastAttackKind, kind, held,
                Inventory.Equipment.Stats.AttackSpeedFactor))
            return false;
        _lastAttackAt = now;
        _lastAttackKind = kind;
        // Whatever struck, no blade or whip is held up any more
        BladeCharge.Lower();
        Whip.Drop();
        // A scythe's sweep owes its harvest, cut as it lands (TryReap)
        _reapOwed = kind == NetAttackKind.ScytheReap && held?.Sweep != null;
        return true;
    }

    private bool _reapOwed;

    /// <summary>
    /// Whether the harvest of this player's last scythe sweep may be cut: a sweep landed (<see cref="TryAttack"/>,
    /// which paces the sweeps) and its harvest is not cut yet. A harvest that may be cut is spent.
    /// </summary>
    public bool TryReap()
    {
        if (!_reapOwed) return false;
        _reapOwed = false;
        return true;
    }

    /// <summary>
    /// Records the creative/flight request a <see cref="NetMessage.PlayerState"/> carried against
    /// what the server granted, and returns whether the client should be told: true only the first
    /// time a request is refused, so it learns its modes once instead of on every state.
    /// </summary>
    public bool ShouldReportModes(NetPlayerFlags requested)
    {
        var modes = requested & (NetPlayerFlags.Creative | NetPlayerFlags.Flying);
        if (modes == GrantedModes)
        {
            _refusedRequest = null;
            return false;
        }
        if (_refusedRequest == modes)
            return false;
        _refusedRequest = modes;
        return true;
    }

    /// <summary>The modes the server grants this player, as player-state flags.</summary>
    public NetPlayerFlags GrantedModes =>
        (Creative ? NetPlayerFlags.Creative : NetPlayerFlags.None)
        | (Flying ? NetPlayerFlags.Flying : NetPlayerFlags.None);

    /// <summary>
    /// Points <see cref="Context"/> at an intent's eye and aim, with this player's current creative
    /// and sneaking flags, before the world applies it.
    /// </summary>
    public void Aim(Vector3 eye, Vector3 direction)
    {
        Context.Eye = eye;
        Context.Forward = direction;
        Context.ViewDirection = direction;
        Context.IsCreative = Creative;
        Context.RemoteSneaking = IsSneaking;
    }

    public int Id { get; }

    /// <summary>The player's name, unique among the players online; it also keys the save file.</summary>
    public string Name { get; }

    /// <summary>Everything this player carries; the server's copy is the truth the client mirrors.</summary>
    public Inventory Inventory { get; } = Inventory.Empty();

    /// <summary>Server-owned: whether creative-only intents (catalog grants and clears) are accepted.</summary>
    public bool Creative { get; set; }

    /// <summary>Server-owned flight flag; only ever set together with <see cref="Creative"/>.</summary>
    public bool Flying { get; set; }

    /// <summary>Whether the server let this player run operator commands when it joined, as its status reports it
    /// to the client for the chat's autocomplete; each command line is judged again when it arrives.</summary>
    public bool IsOperator { get; set; }

    /// <summary>The mob-target view of <see cref="Flying"/>.</summary>
    public bool IsFlying => Flying;

    /// <summary>
    /// The player's health pool, owned by the server: falls, lava and mob hits land here, and the
    /// client only mirrors it. Persisted with the player.
    /// </summary>
    public PlayerHealth Status { get; } = new();

    /// <summary>The player's status effects (its pool's set): mob and spell effects land here, and
    /// <see cref="TickStatus"/> ticks them.</summary>
    public StatusEffectSet Effects => Status.Effects;

    /// <summary>The chest (a block's or a cart's) this player has open, or null (the server keeps it so a move is judged against
    /// that chest only and a change reaches every viewer).</summary>
    public Simulation.Chests.ChestTarget? OpenChest { get; set; }

    public Simulation.Lanterns.LanternTarget? OpenLantern { get; set; }

    /// <summary>The machine whose screen this player has open, or null, and the last report of it sent.</summary>
    public (int X, int Y, int Z)? WatchedMachine { get; set; }

    internal byte[]? MachineReportSent { get; set; }

    /// <summary>The cell of the waystone this player last activated (its screen's waystone, which a trip leaves from), or
    /// null; a trip is still judged on the player standing at it.</summary>
    public (int X, int Y, int Z)? AtWaystone { get; set; }

    /// <summary>The waystone trip waiting for its destination to load, or null. While it waits the player is held over
    /// the destination, immune, and its states move nothing (a correction is awaited); it ends with the landing.</summary>
    public WaystoneArrivalHold? WaystoneTrip { get; set; }

    /// <summary>The registry and discovered-list versions the client's waystone rows were last built from, so the
    /// server sends fresh rows only when either moved.</summary>
    public (int Registry, int Discovered) WaystoneRowsSent { get; set; } = (-1, -1);

    /// <summary>The <see cref="Simulation.Signs.SignManager.Version"/> the client was last sent, so the server sends the
    /// signs' texts only when they moved.</summary>
    public int SignsSent { get; set; } = -1;

    /// <summary>The <see cref="Simulation.Garden.GardenStatues.Version"/> the client was last sent.</summary>
    public int StatuesSent { get; set; } = -1;

    /// <summary>The <see cref="Simulation.Garden.Puzzles.GardenPuzzles.Version"/> the client was last sent.</summary>
    public int GardenPuzzlesSent { get; set; } = -1;

    /// <summary>What the client was last told of the dungeon its player is in, null for none.</summary>
    internal Simulation.Dungeons.Readouts.DungeonReadout? DungeonSent { get; set; }

    /// <summary>What the player's magnifying glass searches the chests for; empty for nothing.</summary>
    public string ChestFilterTerm { get; set; } = "";

    /// <summary>The matches the client was last sent for its term, or null when it has none yet.</summary>
    public HashSet<(int X, int Y, int Z)>? ChestFilterSent { get; set; }

    /// <summary>The player's current health, 0..<see cref="PlayerHealth.MaxHealth"/>.</summary>
    public int Health => Status.Health;

    /// <summary>Whether the player is dead: held, immune and ignored until <see cref="Respawn"/>.</summary>
    public bool IsDead => Status.IsDead;

    /// <inheritdoc />
    public float HealthFraction => Status.Health / (float)Status.Max;

    /// <summary>
    /// The eye this player respawns at, or null for the server's spawn (the fallback
    /// <see cref="Respawn"/> is given). Persisted with the player.
    /// </summary>
    public Vector3? RespawnEye { get; set; }

    /// <summary>
    /// Set whenever the status the client mirrors changed (health, death, a knockback to apply), so
    /// the server sends it a fresh status; the server clears it once one is sent.
    /// </summary>
    public bool StatusDirty { get; set; }

    // The fall state, fed only from accepted states and reset by the server's own teleports
    private readonly FallTracker _fall = new();

    // A mob hit's shove, queued for the client's own physics to apply (the server never simulates
    // a player's body): the newest horizontal impulse wins, the strongest lift is kept
    private Vector3 _pendingKnockback;
    private float _pendingLift;

    // The newest PlayerCorrection issued to this player, and the one its states must ack before
    // their positions count again
    private int _correctionSeq, _awaitedCorrection;

    /// <summary>
    /// Numbers a new <see cref="NetMessage.PlayerCorrection"/> the server is about to send this
    /// player and makes it the one awaited: from here on a state's position is ignored until the
    /// client acks this id (<see cref="AcceptsStatePosition"/>), since states it sent before
    /// snapping still carry the position the correction undid.
    /// </summary>
    public int IssueCorrection() => _awaitedCorrection = ++_correctionSeq;

    /// <summary>
    /// Whether a <see cref="NetMessage.PlayerState"/> acking correction <paramref name="ack"/> may
    /// move the player: only once the client has applied the newest correction it was sent.
    /// </summary>
    public bool AcceptsStatePosition(int ack) => ack >= _awaitedCorrection;

    /// <summary>How fast the server's own gravity is dropping this player's body (blocks per second, downward) while its
    /// client reports nothing (<see cref="StaleStateGravity"/>); 0 otherwise.</summary>
    public float StaleFallSpeed { get; set; }

    /// <summary>What the movement rules remember between this player's states (its hover time and airtime climb).</summary>
    public MovementState Movement { get; } = new();

    /// <summary>
    /// Air jumps this player's worn gear grants per airtime (the cloud boots' <see cref="GearAbility.AirJump"/>),
    /// judged by <see cref="MovementRules"/>.
    /// </summary>
    public int AirJumps => Inventory.Equipment.Has(GearAbility.AirJump) ? 1 : 0;

    /// <summary>What this player's worn gear multiplies a jump's speed by (the spring boots'
    /// <see cref="GearAbility.SpringJump"/>), judged by <see cref="MovementRules"/>.</summary>
    public float GearJumpFactor => PlayerPhysics.GearJumpFactor(Inventory.Equipment.Has(GearAbility.SpringJump));

    /// <summary>Whether this player's worn gear makes the fire wisps friendly (<see cref="GearAbility.WispFriend"/>).</summary>
    public bool IsWispFriend => Inventory.Equipment.Has(GearAbility.WispFriend);

    /// <inheritdoc />
    public ushort HeldItem => Inventory.SelectedCount > 0 ? Inventory.SelectedBlockId : (ushort)0;

    /// <inheritdoc />
    int IMobTarget.PlayerId => Id;

    /// <summary>Whether this player wears boots (<see cref="GearSlot.Feet"/>).</summary>
    public bool FeetCovered => Inventory.Equipment.Wears(GearSlot.Feet);

    /// <summary>Whether the accepted body is in the water deep enough to swim, as of the last accepted state.</summary>
    public bool IsInWater { get; private set; }

    /// <summary>The accepted camera eye position.</summary>
    public Vector3 Position { get; set; }

    /// <summary>The mobs chase and hit this player at its accepted eye.</summary>
    Vector3 IMobTarget.Eye => Position;

    private readonly MotionEstimate _motion = new();

    /// <summary>How the accepted eye has been moving (<see cref="ObserveMotion"/>), which the ring spawners lead.</summary>
    Vector3 IMobTarget.Velocity => _motion.Velocity;

    /// <summary>Feeds the velocity estimate the eye's position this frame; the world's mob update calls it once a
    /// frame for every connected player.</summary>
    public void ObserveMotion(float deltaTime) => _motion.Observe(Position, deltaTime);

    /// <summary>No mob hurts a creative, flying or dead player, nor one held on a waystone trip (it is not really there
    /// yet) or watching a scene.</summary>
    public bool IsImmune => Creative || Flying || IsDead || WaystoneTrip != null || InScene;

    /// <inheritdoc />
    public bool InScene { get; set; }

    /// <summary>The client's cosmetic sneaking flag: mobs notice a sneaking player from half as far.</summary>
    public bool IsSneaking => ((NetPlayerFlags)Flags & NetPlayerFlags.Sneaking) != 0;

    /// <summary>
    /// A mob hit reached this player: a guard the client reported raised blocks what it can turn (no damage, a
    /// weakened shove, the guarding item worn, the block counted for the next status); otherwise the damage comes off
    /// <see cref="Status"/> at once. The shove is queued (<see cref="TakePendingKnockback"/>) for the client to apply,
    /// since only the client simulates its body. A zero direction leaves the queued impulse as it was.
    /// </summary>
    public bool TakeHit(int damage, HitKind kind, Vector3 awayHorizontal, float knockbackSpeed, float lift,
        string? attacker = null)
    {
        // A dodge in progress slips the blow whole, and so does a scene: no damage and no shove
        if (Dodge.IsActive || InScene)
            return false;
        // The guard the client reported raised turns the blow (its stamina is the client's to pay, told by the status)
        if (Status.Guard.TryBlock(kind, awayHorizontal, Yaw, stamina: null, free: true))
        {
            WearGuard();
            _pendingGuardBlocks = (byte)Math.Min(byte.MaxValue, _pendingGuardBlocks + 1);
            GuardBlockUnheard = true;
            QueueKnockback(awayHorizontal, knockbackSpeed * CombatConfig.GuardBlockedKnockbackShare,
                lift * CombatConfig.GuardBlockedKnockbackShare);
            StatusDirty = true;
            return false;
        }
        Status.TakeDamage(damage, DamageSource.Mob, attacker);
        QueueKnockback(awayHorizontal, knockbackSpeed, lift);
        StatusDirty = true;
        return true;
    }

    /// <summary>A blow of the world's own (a falling block): it cannot be guarded or dodged, and shoves nobody.</summary>
    public void TakeBlow(int damage, DamageSource source)
    {
        Status.TakeDamage(damage, source);
        StatusDirty = true;
    }

    // Queues a hit's shove for the client's own physics; a zero direction leaves the queued impulse as it was
    private void QueueKnockback(Vector3 awayHorizontal, float knockbackSpeed, float lift)
    {
        awayHorizontal.Y = 0f;
        if (awayHorizontal.LengthSquared() > 1e-6f)
        {
            _pendingKnockback = Vector3.Normalize(awayHorizontal) * knockbackSpeed;
            Movement.GrantShove(knockbackSpeed);
        }
        _pendingLift = MathF.Max(_pendingLift, lift);
        // The client plays the lift once the status arrives, so its rise must not be judged an air hop
        if (lift > 0f) Movement.GrantLift(lift);
    }

    /// <summary>This player's dodge clock, started by its client's <see cref="NetIntentKind.Dodge"/> intent: no mob
    /// hit lands while it runs (<see cref="TakeHit"/>).</summary>
    public PlayerDodge Dodge { get; } = new();

    private byte _pendingGuardBlocks;

    /// <summary>Whether the guard turned a blow the players near have not heard yet: set by <see cref="TakeHit"/>, cleared
    /// by the tick that queues the guarding item's sound for them (the guarding player's own client plays its own).</summary>
    public bool GuardBlockUnheard { get; set; }

    /// <summary>Hands over the number of blows the guard blocked since the last status (for it to tell the client) and
    /// clears it.</summary>
    public byte TakePendingGuardBlocks()
    {
        var blocks = _pendingGuardBlocks;
        _pendingGuardBlocks = 0;
        return blocks;
    }

    // A block wears the guarding item (a shield), which the next inventory snapshot shows the client
    private void WearGuard()
    {
        var instance = Status.Guard.Offhand ? Inventory.OffhandToolInstance : Inventory.ToolInstanceAt(Inventory.SelectedIndex);
        if (instance <= 0 || Inventory.ToolDurabilityLeft(instance) == null) return;
        Inventory.DamageTool(instance, CombatConfig.GuardWearPerBlock);
        InventoryChanged = true;
    }

    /// <summary>
    /// Follows the guard the client reports (<see cref="NetPlayerFlags.Guarding"/>): a fresh report raises whatever
    /// guards in this player's hands (<see cref="GuardRules.SourceOf"/>), which comes up after its item's raise time; a
    /// dropped report lowers it. The server never pays the stamina: the client only reports a guard it can afford.
    /// </summary>
    public void UpdateGuard(float dt)
    {
        var guard = Status.Guard;
        if (((NetPlayerFlags)Flags & NetPlayerFlags.Guarding) == 0 || IsDead)
        {
            guard.Lower();
            return;
        }
        var source = GuardRules.SourceOf(Inventory, out var offhand);
        if (guard.State == GuardState.Lowered && source != null)
            guard.Raise(source, offhand, stamina: null, free: true);
        guard.Update(dt, source);
    }

    /// <summary>Restores up to <paramref name="amount"/> HP at once and marks the status for the next send.</summary>
    public void Heal(int amount)
    {
        if (Status.Heal(amount)) StatusDirty = true;
    }

    /// <summary>A frost mob's cold on this player (<see cref="PlayerHealth.Chill"/>); the status goes out again once the
    /// gauge crossed a wire step. Nothing while no hit can hurt it (creative, flight).</summary>
    public void Chill(float amount)
    {
        if (IsImmune) return;
        var before = Status.Exposure.NetCold;
        Status.Chill(amount);
        if (Status.Exposure.NetCold != before) StatusDirty = true;
    }

    /// <summary>Whether this player's death has been announced in the chat (the server says it
    /// once per death, and again after a respawn).</summary>
    public bool DeathAnnounced { get; set; }

    /// <summary>The health the last tick sounded up to: a drop below it since is a blow (or a death) the players near
    /// hear (<see cref="Audio.SfxLibrary.PlayerDamageGroup"/>).</summary>
    public int SoundedHealth { get; set; }

    /// <summary>
    /// Hands over the knockback queued since the last call (a horizontal impulse in blocks/s and an
    /// upward lift) and clears it. Returns whether any was queued.
    /// </summary>
    public bool TakePendingKnockback(out Vector3 impulse, out float lift)
    {
        impulse = _pendingKnockback;
        lift = _pendingLift;
        _pendingKnockback = Vector3.Zero;
        _pendingLift = 0f;
        return impulse.LengthSquared() > 0f || lift > 0f;
    }

    /// <summary>Whether the last accepted state stood on the ground (<see cref="IMobTarget.IsGrounded"/>).</summary>
    public bool IsGrounded { get; private set; } = true;

    /// <summary>
    /// Feeds the fall rule one accepted <see cref="NetMessage.PlayerState"/> (called only when the
    /// state's position was taken), billing a landing to <see cref="Status"/>. The teleport bound is
    /// the distance the accepted position itself may move over <paramref name="stateGapSeconds"/>
    /// (<see cref="NetValidation.AllowedDistance"/>), so nothing an accepted state can do is ever
    /// mistaken for a teleport; only the server's own teleports reset the fall. A dead player, or
    /// one whose surroundings are not loaded (<see cref="PlayerBodyProbe.IsKnown"/>), is not judged.
    /// Returns the drop in blocks the state landed (0 when it landed nothing, or in water), which works a
    /// bellows the body came down on. A body one of <paramref name="platforms"/> (the live mobs) may be holding
    /// (<see cref="MobPlatforms.Supports"/>) stands on it, and a landing there is cushioned. A fall under a fall-immune effect
    /// (<see cref="StatusEffectSet.FallImmune"/>, a collapsing tower's featherfall) bills no damage.
    /// </summary>
    public float ObserveAcceptedState(ChunkManager chunks, double stateGapSeconds, IReadOnlyList<Mob>? platforms = null)
    {
        if (IsDead || !PlayerBodyProbe.IsKnown(Position, chunks))
            return 0f;
        var feet = Position.Y - Camera.EyeHeight;
        var onPlatform = platforms != null && MobPlatforms.Supports(platforms, Position);
        var grounded = onPlatform || PlayerBodyProbe.Grounded(Position, chunks);
        IsGrounded = grounded;
        var inWater = PlayerBodyProbe.InWater(Position, chunks);
        IsInWater = inWater;
        var fall = _fall.Observe(feet, grounded, Flying, inWater, Creative,
            NetValidation.AllowedDistance(stateGapSeconds, NetworkConfig.NetMaxMoveBlocksPerSecond),
            cushioned: onPlatform || PlayerBodyProbe.LandingCushioned(Position, chunks),
            fallImmune: Status.Effects.FallImmune,
            caught: PlayerBodyProbe.HoldsFall(Position, chunks) || HangsOnLedge(chunks) || Riding || Grapple.Anchor != null || Glide.IsOpen);
        // Worn no_fall_damage gear (the feather charm) negates the blow; read from the inventory itself, so it holds
        // even before the first status tick applied the gear, and a negated fall never dirties the status
        if (fall > 0 && !Inventory.Equipment.Has(GearAbility.NoFallDamage))
        {
            Status.TakeDamage(fall, DamageSource.Fall);
            StatusDirty = true;
        }

        // The landing's drop (in water none counts) is what works a bellows the body came down on
        return inWater ? 0f : _fall.LandedDrop;
    }

    /// <summary>
    /// The per-tick half of the status: lava burns a body standing in it, an empty lung drowns one
    /// with its eye under water (creative and flight are immune, an unloaded body is not judged), the
    /// status effects tick (cleared while creative or flying), the damage flash decays and health and
    /// mana regenerate. A dead player is left as it is until <see cref="Respawn"/>, but for its status
    /// effects, which are cleared. A change of the active effects (an expiry here, or an application
    /// since the last tick) marks the status dirty too. The cave biome at the eye is read here as well
    /// (<see cref="EyeCaveBiome"/>, kept as it was while dead) and marks the status dirty only when it changes. The
    /// climate's gauges step under the conditions at the body (<see cref="ClimateProbe"/>, with the world's
    /// <paramref name="sky"/> and lit <paramref name="fires"/>) and mark the status dirty when a gauge crosses a wire step.
    /// </summary>
    public void TickStatus(float dt, ChunkManager chunks, CampfireManager? campfires = null, ClimateSky sky = default,
        IReadOnlyList<IReadOnlyList<Vector3>>? fires = null, Simulation.Fire.BlockFireManager? blockFires = null)
    {
        if (IsDead)
        {
            Status.Effects.Clear();
            NoteEffectMask();
            return;
        }
        _caveProbe.Update(chunks.WorldSource, Position);
        NoteCaveBiome();
        NoteSurfaceBiome(chunks);
        // Worn gear sizes the pools; a change marks the status dirty through the max checks below
        Status.ApplyGear(Inventory.Equipment, simulatesMana: true);
        var before = Status.Health;
        var airBefore = Status.Breath.NetStep;
        var manaBefore = Status.Mana.NetMana;
        var maxManaBefore = Status.Mana.Max;
        var known = PlayerBodyProbe.IsKnown(Position, chunks);
        var inLava = known && PlayerBodyProbe.InLava(Position, chunks);
        Status.UpdateLava(dt, inLava, Creative || Flying);
        if (Status.UpdateHotCarry(dt, HotCarry.Count(Inventory), Creative || Flying)) Toasts.Enqueue(HotCarry.Warning);
        if (Status.UpdateHotGround(dt, known ? HotGround.Under(Position, chunks) : 0f, Creative || Flying || Riding))
            Toasts.Enqueue(HotGround.Warning);
        Status.UpdateCampfire(campfires != null && PlayerBodyProbe.OnLitCampfire(Position, campfires)
                              || blockFires != null && PlayerBodyProbe.InBlockFire(Position, blockFires), Creative || Flying);
        // Drowning: an unloaded body is not judged, so it never drains (it refills)
        var underWater = known && PlayerBodyProbe.CannotBreathe(Position, chunks);
        Status.UpdateBreath(dt, underWater, Creative || Flying || Riding);
        Status.UpdateSuffocation(dt, known && BodyCollision.HeadStuck(Position, chunks), IsImmune || Riding);
        // An unloaded body is mild; a hit changes the health, which marks the status itself
        var heatBefore = Status.Exposure.NetHeat;
        var coldBefore = Status.Exposure.NetCold;
        var climate = known
            ? _climateProbe.Sample(dt, chunks, Position, PlayerBodyProbe.InWetFluid(Position, chunks), sky, fires ?? [])
            : ClimateConditions.Mild;
        Status.UpdateClimate(dt, climate, Creative || Flying);
        if (Status.Exposure.NetHeat != heatBefore || Status.Exposure.NetCold != coldBefore)
            StatusDirty = true;
        Status.UpdateEffects(dt, Creative || Flying);
        NoteEffectMask();
        UpdateContact(dt, chunks);
        UpdateGuard(dt);
        Dodge.Update(dt);
        Status.Update(dt);
        // Regeneration: the sprint bit is the client's own claim, but it only ever slows its sender's healing
        Status.UpdateRegen(dt, ((NetPlayerFlags)Flags & NetPlayerFlags.Sprinting) != 0, Creative || Flying);
        Status.UpdateMana(dt);
        // Mana is reported in whole units, so a regenerating pool sends about one status a second
        if (Status.Health != before || Status.IsDead || Status.Breath.NetStep != airBefore
            || Status.Mana.NetMana != manaBefore || Status.Mana.Max != maxManaBefore)
            StatusDirty = true;
    }

    // The climate read at this player's body
    private readonly ClimateProbe _climateProbe = new();

    // The effect mask the client was last told about (or is about to be, once StatusDirty is answered)
    private uint _reportedEffectMask;

    // Marks the status dirty when the active effects differ from the last reported mask
    private void NoteEffectMask()
    {
        var mask = Status.Effects.Mask;
        if (mask == _reportedEffectMask)
            return;
        _reportedEffectMask = mask;
        StatusDirty = true;
    }

    // The eye's cave biome probe (CB-3, memoized per cell) and the biome the client was last told about
    private readonly EyeCaveBiomeProbe _caveProbe = new();
    private CaveBiome _reportedCaveBiome;
    private byte _reportedCaveGlow;

    /// <summary>The cave biome at the player's eye (plain outside caves), sent in its <c>PlayerStatus</c>.</summary>
    public CaveBiome EyeCaveBiome => _caveProbe.Current;

    /// <summary>How strongly the underground jungle's haze glows at the player's eye, sent beside it.</summary>
    public byte EyeCaveGlow => _caveProbe.Glow;

    // Marks the status dirty when the eye's cave biome or its glow differs from the last reported one
    private void NoteCaveBiome()
    {
        if (_caveProbe.Current == _reportedCaveBiome && _caveProbe.Glow == _reportedCaveGlow)
            return;
        (_reportedCaveBiome, _reportedCaveGlow) = (_caveProbe.Current, _caveProbe.Glow);
        StatusDirty = true;
    }

    // The eye's surface biome probe (memoized per column) and the biome the client was last told about
    private readonly EyeSurfaceBiomeProbe _surfaceProbe = new();
    private (Biome Biome, bool InBambooForest) _reportedSurface;

    /// <summary>The surface biome under the player's eye, sent in its <c>PlayerStatus</c> for the client's sky, fog
    /// and mist.</summary>
    public Biome EyeSurfaceBiome => _surfaceProbe.Current;

    /// <summary>Whether that column lies in a bamboo forest, sent beside it for the biome's shown name.</summary>
    public bool EyeInBambooForest => _surfaceProbe.InBambooForest;

    // Reads the eye's surface biome and marks the status dirty when it differs from the last reported one
    private void NoteSurfaceBiome(ChunkManager chunks)
    {
        _surfaceProbe.Update(chunks.WorldSource, Position);
        var surface = (_surfaceProbe.Current, _surfaceProbe.InBambooForest);
        if (surface == _reportedSurface)
            return;
        _reportedSurface = surface;
        StatusDirty = true;
    }

    // A cactus pricks the reported body beside it, thorns the one moving through them; creative and flying are immune.
    // The same rule singleplayer's LocalPlayer.UpdateContact runs on its own pool.
    private void UpdateContact(float dt, ChunkManager chunks)
    {
        var immune = Creative || Flying;
        var feet = Position - new Vector3(0f, Camera.EyeHeight, 0f);
        var touch = immune || !PlayerBodyProbe.IsKnown(Position, chunks)
            ? default
            : ContactDamage.Touching(chunks, feet, PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight);
        var damage = _contact.Tick(dt, touch, feet, out var carrier);
        if (damage > 0)
            Status.TakeDamage(damage, DamageSource.Cactus);
        if (carrier != null)
            StatusEffects.Apply(Status, immune, carrier.Effect!, carrier.EffectScale);
    }

    private readonly ContactTicker _contact = new();

    /// <summary>
    /// The server moves the player: the accepted eye jumps to <paramref name="eye"/> and the fall
    /// and the movement memory (hover time, airtime climb, lift credit) are forgotten, since a
    /// teleport is never a fall, a hover or a climb.
    /// </summary>
    public void Teleport(Vector3 eye)
    {
        Position = eye;
        Aim(eye, Forward);
        _fall.Reset(eye.Y - Camera.EyeHeight, grounded: false);
        Movement.Reset();
        Grapple.Clear();
        Glide.Clear();
    }

    /// <summary>
    /// Forgets the fall built up so far, at the current position (after a correction). The movement
    /// memory is kept on purpose: a correction never refills the airtime rise budget, so being
    /// corrected again and again cannot climb.
    /// </summary>
    /// <summary>The player's grappling hook as the server accepted it (<see cref="GrappleClaim"/>): its hold keeps the
    /// movement rules and the fall off a hanging body, and the others are shown it.</summary>
    public GrappleClaim Grapple { get; } = new();

    /// <summary>The hook this player may throw: the one worn in its grapple slot, while it is alive, on foot and not
    /// flying; null otherwise.</summary>
    public GrappleProfile? WornGrapple => IsDead || Riding || Flying ? null : Inventory.Equipment.Grapple;

    /// <summary>The player's open glider as the server accepted it (<see cref="GlideClaim"/>): it holds the fall and both
    /// hands, and the others are shown it.</summary>
    public GlideClaim Glide { get; } = new();

    /// <summary>The glider this player may open: the one it wears, while it is alive, on foot and not flying; null
    /// otherwise.</summary>
    public GearItem? WornGlider => IsDead || Riding || Flying ? null : Inventory.Equipment.Glider;

    /// <summary>Whether both hands are taken, on a ledge or on an open glider: its world intents that need one are refused
    /// meanwhile (<see cref="IntentReplay"/>).</summary>
    public bool HandsTaken => LedgeClaimed || Glide.IsOpen;

    /// <summary>Whether the player sits on a mount (<see cref="Player.Riding.Rides"/>): it neither falls nor lands.</summary>
    public bool Riding { get; set; }

    public void ResetFall() => _fall.Reset(Position.Y - Camera.EyeHeight, grounded: false);

    /// <summary>
    /// Brings a dead player back: full health, at its <see cref="RespawnEye"/> or else
    /// <paramref name="fallbackEye"/> (the server's spawn), with the fall forgotten.
    /// </summary>
    public void Respawn(Vector3 fallbackEye)
    {
        Status.Respawn();
        Teleport(RespawnEye ?? fallbackEye);
        StatusDirty = true;
    }

    public float Yaw { get; set; }

    public float Pitch { get; set; }

    /// <summary>The state flags the client last reported, rebroadcast in the player list.</summary>
    public byte Flags { get; set; }

    /// <summary>The ledge hold the client last reported (<see cref="LedgeClimb.ToWire"/>: 0 for none, else the climb's
    /// progress), rebroadcast in the player list while <see cref="LedgeClaimed"/>.</summary>
    public byte LedgeReport { get; set; }

    /// <summary>
    /// Whether this player may be on a ledge as the server sees it: its client reports a hold, its worn gear grants
    /// <see cref="GearAbility.LedgeClimb"/> and it is not flying. The movement rules take such a body as held only where
    /// the cells really make a ledge (<see cref="LedgeRules.HoldsBody"/>, <see cref="HoldsLedge"/>); its hands are
    /// taken meanwhile (<see cref="HandsTaken"/>).
    /// </summary>
    public bool LedgeClaimed => LedgeReport != 0 && !Flying && Inventory.Equipment.Has(GearAbility.LedgeClimb);

    /// <summary>Whether the accepted body hangs from (or climbs) a ledge: <see cref="LedgeClaimed"/> and at one in
    /// <paramref name="chunks"/>. Like ground under the feet, it holds the fall and keeps the server's own gravity off.</summary>
    public bool HoldsLedge(ChunkManager chunks) => LedgeClaimed && LedgeRules.HoldsBody(Position, chunks);

    // Whether the accepted body hangs from a ledge (LedgeRules.HangsBody), which is what ends a fall: standing beside a
    // step, or high up a climb, it does not
    private bool HangsOnLedge(ChunkManager chunks) => LedgeClaimed && LedgeRules.HangsBody(Position, chunks);

    /// <summary>The swing this player last made (a <see cref="NetPlayerAction"/>), rebroadcast so
    /// other clients can play it on this player's model.</summary>
    public NetPlayerAction LastAction { get; private set; }

    /// <summary>Moves on every <see cref="NoteAction"/>, so a client sees a repeat of the same swing.</summary>
    public byte ActionSeq { get; private set; }

    /// <summary>Records a swing for the next player list broadcast.</summary>
    public void NoteAction(NetPlayerAction action)
    {
        LastAction = action;
        unchecked { ActionSeq++; }
    }

    /// <summary>Server clock of the last accepted <see cref="NetMessage.PlayerState"/>.</summary>
    public double LastStateAt { get; set; }

    /// <summary>
    /// Set when the server changed this inventory outside an intent (a drop picked up), so the next
    /// pump sends this player a fresh snapshot; cleared once one is sent.
    /// </summary>
    public bool InventoryChanged { get; set; }

    private readonly List<PickupNote> _pickups = [];

    /// <summary>What this player collected or was given since the last pump, one note an item, which their client's HUD
    /// is sent as <see cref="NetMessage.OwnPickups"/>.</summary>
    public IReadOnlyList<PickupNote> Pickups => _pickups;

    /// <summary>Notes a pickup for the player's HUD, adding it to the item's note when one waits already.</summary>
    public void NotePickup(PickupNote note)
    {
        var index = _pickups.FindIndex(p => p.ItemId == note.ItemId);
        if (index >= 0)
        {
            var waiting = _pickups[index];
            _pickups[index] = note with { Count = waiting.Count + note.Count, First = waiting.First || note.First };
        }
        else if (_pickups.Count < NetworkConfig.NetPickupFxPerBroadcast)
        {
            _pickups.Add(note);
        }
    }

    /// <summary>Forgets the noted pickups once they are sent.</summary>
    public void ClearPickups() => _pickups.Clear();

    /// <summary>Toasts the world raised for this player (a map's read, <c>MapReadings</c>), oldest first; the next pump
    /// sends each to its client as a <see cref="NetMessage.Toast"/>.</summary>
    public Queue<string> Toasts { get; } = new();

    /// <summary>Whether a pickup of an id would fit this player's inventory (a cached method group).</summary>
    public Func<ushort, bool> CanAcceptDrop { get; }

    /// <summary>Unit look direction from <see cref="Yaw"/> and <see cref="Pitch"/>.</summary>
    public Vector3 Forward => Vector3Utils.FromYawPitch(Yaw, Pitch);

    /// <inheritdoc />
    public Vector3 Facing => Forward;

    /// <summary>
    /// Applies a saved player file: the pose when it has one, the inventory, health and mana (through
    /// <see cref="SavedPlayerPools.Apply"/>, known parts before mana), the respawn eye, and the modes only as far as <paramref name="allowCreative"/> lets this server grant them.
    /// Returns whether a position was restored, so the caller can spawn the player where they left.
    /// </summary>
    public bool Restore(PlayerSaveData? saved, bool allowCreative)
    {
        if (saved != null)
            SavedPlayerPools.Apply(saved, Inventory, Status);
        if (saved?.Quests != null)
            Quests.Import(saved.Quests);
        Quests.Bind(Inventory);
        if (saved == null)
            return false;
        if (saved.RespawnEye is { Length: 3 } r)
            RespawnEye = new Vector3(r[0], r[1], r[2]);
        Creative = allowCreative && saved.Creative == true;
        Flying = Creative && saved.Flying == true;
        Yaw = saved.Yaw ?? Yaw;
        Pitch = saved.Pitch ?? Pitch;
        if (saved.Position is not { Length: 3 } p)
            return false;
        Position = new Vector3(p[0], p[1], p[2]);
        return true;
    }

    /// <summary>The player as its save file records it (no lighting clock: that is the world's), its eye at
    /// <paramref name="at"/> when that is not where it is (a rider is saved on its feet).</summary>
    public PlayerSaveData Capture(Vector3? at = null) => new()
    {
        Position = [(at ?? Position).X, (at ?? Position).Y, (at ?? Position).Z],
        Yaw = Yaw,
        Pitch = Pitch,
        Creative = Creative,
        Flying = Flying,
        Health = Status.Health,
        Mana = Status.Mana.Current,
        RespawnEye = RespawnEye is { } r ? [r.X, r.Y, r.Z] : null,
        Inventory = Inventory.Export(),
        Quests = Quests.Export(),
        Arcana = Inventory.Arcana.Export(),
    };
}
