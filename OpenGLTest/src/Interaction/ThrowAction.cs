using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Discovery;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Status;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// Throwing: the Q-drop of the selected slot onto the ground, the local player's throw charge and
/// release, a server player's throw, and the flying thrown items (which strike a mob or land as a
/// drop) together with the per-frame projectile list the renderer and the mirror read. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class ThrowAction
{
    private readonly World _world;
    private readonly ChunkManager _chunkManager;
    private readonly DropManager _dropManager;
    private readonly GoblinManager? _goblins;
    private readonly HellMobManager? _hellMobs;
    private readonly SkyMobManager? _skyMobs;
    private readonly CaveMobManager? _caveMobs;
    private readonly SkeletonManager? _skeletons;
    private readonly SkeletonKingManager? _kings;
    private readonly List<Mob> _mobs;
    private readonly List<ThrownProjectile> _projectiles;
    private readonly bool _clientMode;
    // The canopy a javelin biting into a trunk shakes (null on a headless server, which shows nothing)
    private readonly LeafParticleSystem? _leaves;
    private readonly List<Vector3> _shudderCells = [];
    private readonly List<(Vector3 Cell, ushort Id)> _shudderLeaves = [];

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private Inventory Inventory => _world.Inventory;
    private MobStrikes Strikes => _world.Strikes;

    internal ThrowAction(World world, ChunkManager chunkManager, DropManager dropManager, GoblinManager? goblins,
        HellMobManager? hellMobs, CaveMobManager? caveMobs, SkeletonManager? skeletons, SkeletonKingManager? kings,
        SandwormManager? sandworms, WildlifeManager? wildlife, List<Mob> mobs, List<ThrownProjectile> projectiles,
        bool clientMode, LeafParticleSystem? leaves, SkyMobManager? skyMobs = null)
    {
        _leaves = leaves;
        _skyMobs = skyMobs;
        _kings = kings;
        _sandworms = sandworms;
        _wildlife = wildlife;
        _hellMobs = hellMobs;
        _caveMobs = caveMobs;
        _skeletons = skeletons;
        _world = world;
        _chunkManager = chunkManager;
        _dropManager = dropManager;
        _goblins = goblins;
        _mobs = mobs;
        _projectiles = projectiles;
        _clientMode = clientMode;
    }

    private readonly List<ThrownProjectile> _thrown = [];
    // The stick the local player just threw, until the intent it goes out with is known (TagNewestThrow)
    private LitStick? _newestStick;

    /// <summary>The players' throws in flight (on a client, its cosmetic copies), for the save.</summary>
    internal IReadOnlyList<ThrownProjectile> Thrown => _thrown;

    private float _throwChargeSeconds;
    private ushort _throwItemId;
    private double _boltReadyAt;
    private bool _throwOffhand;

    internal bool IsThrowCharging { get; private set; }

    internal float ThrowCharge01 => MathUtils.Clamp01(_throwChargeSeconds / PlayerConfig.ThrowChargeSeconds);

    /// <summary>Rebuilds the projectile list (<c>_projectiles</c>) from the player's throws, the
    /// goblins' stones, the hell casters' fire bolts, the shardlings' crystal shards, the spiders' webs, the scorpions'
    /// spat venom, the ashcallers' and the Magma Elemental's magma bolts and its smash's boulders, the skeletons' arrows, the Skeleton Kings'
    /// bones, the Lost Garden's seeds, the sandworm's spat sand, the venom spitters' globs, the fire wisps' firebolts and the galeraptors' feathers
    /// and boulders, with indexed loops so a frame allocates no enumerator. A client's managers fly none of those: it draws its
    /// own throws and the server's projectiles instead (<see cref="Networking.Client.ClientMirror.Projectiles"/>).</summary>
    internal void RefreshProjectiles()
    {
        _projectiles.Clear();
        AddProjectiles(_thrown);
        if (_clientMode) AddProjectiles(_world.ClientMirror.Projectiles);
        if (_goblins != null) AddProjectiles(_goblins.Stones);
        if (_hellMobs != null) AddProjectiles(_hellMobs.Bolts);
        if (_skyMobs != null)
        {
            AddProjectiles(_skyMobs.Feathers);
            AddProjectiles(_skyMobs.Boulders);
        }
        if (_caveMobs != null)
        {
            AddProjectiles(_caveMobs.Shards);
            AddProjectiles(_caveMobs.Webs);
            AddProjectiles(_caveMobs.Spits);
            AddProjectiles(_caveMobs.Bolts);
            AddProjectiles(_caveMobs.Boulders);
            AddProjectiles(_caveMobs.Curses);
        }
        AddProjectiles(_world.Populations.GardenMobs.Seeds);
        AddProjectiles(_world.Populations.GardenMobs.Bolts);
        AddProjectiles(_world.Landmarks.Pyramids.Darts);
        AddProjectiles(_world.Landmarks.Shrines.Darts);
        if (_skeletons != null) AddProjectiles(_skeletons.Arrows);
        if (_kings != null) AddProjectiles(_kings.Bones);
        if (_sandworms != null)
        {
            AddProjectiles(_sandworms.Spits);
            AddProjectiles(_sandworms.Globs);
            AddProjectiles(_sandworms.VenomGobs);
            AddProjectiles(_sandworms.VenomGlobs);
        }
        if (_wildlife != null)
        {
            AddProjectiles(_wildlife.Globs);
            AddProjectiles(_wildlife.Firebolts);
            AddProjectiles(_wildlife.Boulders);
            AddProjectiles(_wildlife.Rocks);
            AddProjectiles(_wildlife.FrostBolts);
        }
    }

    private readonly SandwormManager? _sandworms;
    private readonly WildlifeManager? _wildlife;

    private void AddProjectiles(IReadOnlyList<ThrownProjectile> flying)
    {
        for (var i = 0; i < flying.Count; i++)
            _projectiles.Add(flying[i]);
    }

    /// <summary>
    /// Releases a throw of <paramref name="player"/>'s selected throwable at
    /// <paramref name="charge01"/> from the player's eye along its view, spending the unit unless
    /// the player is creative. False, spending nothing, when the selected slot holds nothing
    /// throwable.
    /// </summary>
    internal bool ThrowFor(PlayerContext player, float charge01)
    {
        if (!IsPlaying) return false;
        var inventory = player.Inventory;
        using var hand = inventory.UseHand(OffhandThrows(inventory));
        var id = inventory.SelectedBlockId;
        if (id == 0 || inventory.SelectedCount <= 0) return false;
        if (ItemRegistry.TryGet(id) is not { } item || !item.ThrowsAt(charge01)) return false;
        // The thrower's own client paces its bolts; one early by more than the network's jitter is refused
        if (item.ThrowBolt != null && _world.Clock.Now < player.BoltReadyAt - PlayerConfig.ThrowBoltSlackSeconds) return false;
        if (!TryLaunchThrow(inventory, item, MathUtils.Clamp01(charge01), player.Eye, player.ViewDirection,
                player.IsCreative, player.PlayerId, player.Health)) return false;
        if (item.ThrowBolt is { } bolt) player.BoltReadyAt = _world.Clock.Now + bolt.CooldownSeconds;
        return true;
    }

    /// <summary>
    /// Shoots <paramref name="player"/>'s bow drawn to <paramref name="charge01"/> from the player's eye along its view:
    /// the bow in the main hand (the offhand when <paramref name="offhand"/>) spends one of its ammo, unless the player
    /// is creative, and the arrow (or each of a volley bow's, <see cref="LooseArrows"/>) flies at the speed and damage
    /// the draw gives (<see cref="BowShot"/>). False, spending
    /// nothing, when that hand holds no bow, the release drew too little to fire or there is no ammo. On a connected
    /// client the arrow is the cosmetic copy of the server's (<see cref="TagNewestThrow"/>).
    /// </summary>
    internal bool ShootFor(PlayerContext player, float charge01, bool offhand)
    {
        if (!IsPlaying) return false;
        var inventory = player.Inventory;
        if (offhand && !inventory.OffhandUsable) return false;
        Item? held;
        using (inventory.UseHand(offhand))
            held = inventory.HeldItem;
        if (held?.Bow is not { } bow || !BowShot.Fires(charge01)) return false;
        var ammo = BowShot.AmmoIn(bow, inventory);
        if (ammo == 0 && player.IsCreative) ammo = bow.AmmoId;
        if (ammo == 0 || !player.IsCreative && inventory.Remove(ammo, 1) != 1) return false;
        LooseArrows(held.Id, bow, ammo, player, charge01);
        return true;
    }

    /// <summary>
    /// Sets the arrows of one shot flying: <see cref="BowProfile.Arrows"/> of them, parallel and
    /// <see cref="BowProfile.Spread"/> apart about the aim line. One unit of ammo was spent, so only the first can be
    /// picked back up (<see cref="ThrownProjectile.Conjured"/>). An arrow whose place beside the aim line is inside a
    /// wall the archer hugs starts on the line instead.
    /// </summary>
    private void LooseArrows(ushort bowId, BowProfile bow, ushort ammo, PlayerContext player, float charge01)
    {
        var forward = player.ViewDirection;
        var line = player.Eye + forward * 0.6f;
        var (right, _) = BowString.ViewAxes(forward);
        var critical = BowShot.Critical(charge01);
        var volley = bow.Arrows > 1 ? new ArrowVolley(critical ? bow.Pin : null) : null;
        for (var i = 0; i < bow.Arrows; i++)
        {
            var origin = line + right * BowProfile.OffsetOf(i, bow.Arrows, bow.Spread);
            if (ThrownProjectile.TrySolidUnder(origin, _chunkManager, out _)) origin = line;
            _thrown.Add(new ThrownProjectile(ammo, origin, BowShot.Velocity(bow, forward, charge01),
                BowShot.Damage(bow, charge01, ammo), 1f, bow.GravityScale, PlayerConfig.BowArrowLifetimeSeconds)
            {
                ThrowerId = player.PlayerId,
                Critical = critical,
                Draw = MathUtils.Clamp01(charge01),
                BowId = bowId,
                Shot = true,
                Volley = volley,
                Conjured = i > 0,
                Webs = bow.Webs,
            });
            if (i == 0 && bow.Swarm is { } swarm) _world.Swarms.Follow(_thrown[^1], swarm, charge01, player.Health);
        }
    }

    /// <summary>
    /// Throws the selected slot onto the ground in front of the player: one unit, or the whole
    /// stack when <paramref name="wholeStack"/> is set. Works for blocks and pure items alike;
    /// does nothing when the slot is empty. Whatever is thrown leaves as one pile carrying every unit
    /// (<see cref="ItemDrop.Count"/>), which flies and lands as one thing and picks back up whole.
    /// Does nothing unless the world is playing: nothing may edit an unloaded world.
    /// </summary>
    internal void ThrowSelected(bool wholeStack = false) =>
        ThrowSelected(wholeStack, Camera.Position, Camera.ViewDirection, Inventory);

    /// <summary>
    /// <see cref="ThrowSelected(bool)"/> out of <paramref name="inventory"/>, from an explicit
    /// <paramref name="eye"/> along <paramref name="forward"/> (a unit vector): what a server runs
    /// for a client's Q-drop, which must leave from that player and out of that player's own
    /// inventory, not from the server's camera. Returns whether anything was thrown.
    /// </summary>
    internal bool ThrowSelected(bool wholeStack, Vector3 eye, Vector3 forward, Inventory inventory) =>
        ThrowItem(inventory.SelectedBlockId, inventory.SelectedToolInstance, wholeStack ? int.MaxValue : 1, eye, forward,
            inventory);

    /// <summary>Throws an item of the local player's inventory, in hand or not (the Q key over the open [E] panel).</summary>
    internal void ThrowItem(ushort id, int instance, int count) =>
        ThrowItem(id, instance, count, Camera.Position, Camera.ViewDirection, Inventory);

    /// <summary>
    /// Throws the tool or gear <paramref name="instance"/>, or for 0 up to <paramref name="count"/> units of the
    /// stackable <paramref name="id"/>, out of <paramref name="inventory"/>. A worn piece comes off. Returns whether
    /// anything was thrown: false for what the inventory does not hold or a count under one, so a server may pass a
    /// client's word straight in (it never throws more than is held).
    /// </summary>
    internal bool ThrowItem(ushort id, int instance, int count, Vector3 eye, Vector3 forward, Inventory inventory)
    {
        if (!IsPlaying) return false;

        // A tool is one instance: it leaves the pool and every slot holding it
        if (instance != 0)
        {
            var stack = inventory.GetToolStack(instance);
            if (stack == null) return false;
            _dropManager.SpawnInstance(stack, eye + forward * .6f,
                forward * 4f + Vector3.UnitY * 1.5f, PlayerConfig.ThrownPickupDelaySeconds, laidDown: true);
            _dropManager.Drops[^1].ThrownFrom = inventory;
            inventory.RemoveTool(instance);
            return true;
        }

        // Spent first, so only what really left the pool drops, as one pile
        var units = inventory.Remove(id, count);
        _dropManager.SpawnAt(id, eye + forward * 0.6f, forward * 4f + Vector3.UnitY * 1.5f,
            PlayerConfig.ThrownPickupDelaySeconds, units, laidDown: true);
        if (units <= 0) return false;
        _dropManager.Drops[^1].ThrownFrom = inventory;
        return true;
    }

    /// <summary>Starts charging a throw of the selected throwable, or throws one that flies as a bolt at once
    /// (<see cref="Item.ThrowBolt"/>). False unless the world is playing: nothing may edit an unloaded world.</summary>
    internal bool TryBeginThrowCharge()
    {
        if (!IsPlaying) return false;
        if (IsThrowCharging) return true;
        _throwOffhand = OffhandThrows(Inventory);
        using var hand = Inventory.UseHand(_throwOffhand);
        var id = Inventory.SelectedBlockId;
        if (id == 0 || Inventory.SelectedCount <= 0) return false;
        if (ItemRegistry.TryGet(id) is not { IsThrowable: true } item) return false;
        if (item.ThrowBolt is { } bolt) return ThrowNow(item, bolt);
        IsThrowCharging = true;
        _throwChargeSeconds = 0f;
        _throwItemId = id;
        Player.StartThrowCharge(_throwOffhand);
        return true;
    }

    // A held button throws the next one as soon as the item's pause is over
    private bool ThrowNow(Item item, ThrowBolt bolt)
    {
        if (_world.Clock.Now < _boltReadyAt || !Launch(item, 1f)) return false;
        _boltReadyAt = _world.Clock.Now + bolt.CooldownSeconds;
        return true;
    }

    // Throws one of the local player's items, tells the server, and swings the arm after it
    private bool Launch(Item item, float charge01)
    {
        // On the move the throw strays from the crosshair; the strayed aim is what the server is told to throw along
        var aim = AimSpread.Stray(Camera.ViewDirection, Camera.Velocity, Random.Shared);
        bool launched;
        using (Inventory.UseHand(_throwOffhand))
            launched = TryLaunchThrow(Inventory, item, charge01, Camera.Position, aim, Camera.IsCreative, thrower: 0,
                _world.LocalPlayer.LocalContext().Health);
        if (!launched) return false;
        _world.RaiseIntent(WorldIntent.Throw(Camera.AimEye, aim, charge01));
        Camera.NotifyPlayerAction();
        _world.Sounds.Play(SfxLibrary.ThrowGroup);
        Player.ReleaseThrow(charge01, _throwOffhand);
        return true;
    }

    /// <summary>Advances a held throw charge. Does nothing unless the world is playing: nothing
    /// may edit an unloaded world.</summary>
    internal void UpdateThrowCharge(float deltaTime)
    {
        if (!IsPlaying) return;
        if (!IsThrowCharging) return;
        _throwChargeSeconds = Math.Min(_throwChargeSeconds + Math.Max(0f, deltaTime), PlayerConfig.ThrowChargeSeconds);
        bool stillHeld;
        using (Inventory.UseHand(_throwOffhand))
            stillHeld = Inventory.SelectedBlockId == _throwItemId && Inventory.SelectedCount > 0;
        if (!stillHeld)
        {
            IsThrowCharging = false;
            Player.CancelThrowCharge();
            return;
        }
        Player.UpdateThrowCharge(ThrowCharge01);
    }

    /// <summary>Cancels a held throw charge. Does nothing unless the world is playing: nothing
    /// may touch an unloaded world's player state.</summary>
    internal void CancelThrowCharge()
    {
        if (!IsPlaying) return;
        IsThrowCharging = false;
        Player.CancelThrowCharge();
    }

    /// <summary>Releases a charged throw. False unless the world is playing: nothing may edit an
    /// unloaded world. On a connected client the projectile is a cosmetic copy: the throw goes
    /// out as an intent and the server launches the one that deals damage and lands as a drop.</summary>
    internal bool ReleaseThrow()
    {
        if (!IsPlaying) return false;
        if (!IsThrowCharging) return false;
        IsThrowCharging = false;
        var charge01 = MathUtils.Clamp01(_throwChargeSeconds / PlayerConfig.ThrowChargeSeconds);
        // Let go before the item's wind-up was far enough along: the arm drops and nothing is thrown
        if (ItemRegistry.TryGet(_throwItemId) is { } item && item.ThrowsAt(charge01) && Launch(item, charge01)) return true;
        Player.CancelThrowCharge();
        return false;
    }

    /// <summary>Whether a right-click throw leaves the offhand: it does when the offhand holds a throwable and the main
    /// hand holds none, since the main hand takes every right-click it can use first.</summary>
    internal static bool OffhandThrows(Inventory inventory) =>
        inventory.OffhandUsable && inventory.OffhandCount > 0 && inventory.OffhandItem is { IsThrowable: true }
        && !(inventory.SelectedCount > 0 && inventory.HeldItem is { IsThrowable: true });

    /// <summary>
    /// Launches one <paramref name="item"/> out of <paramref name="inventory"/>'s selected slot from
    /// <paramref name="eye"/> along <paramref name="forward"/> at <paramref name="charge01"/>,
    /// spending the unit unless <paramref name="creative"/>. False, spending nothing, when the slot
    /// no longer holds that item. The release half of a throw, apart from the local player's
    /// charge and arm pose. One that flies as a bolt (<see cref="Item.ThrowBolt"/>) keeps its own speed and pull, is gone
    /// where it ends and counts as <paramref name="striker"/>'s hit; an explosive (<see cref="Item.Explosive"/>) leaves
    /// the hand with its fuse lit.
    /// </summary>
    private bool TryLaunchThrow(Inventory inventory, Item item, float charge01, Vector3 eye, Vector3 forward, bool creative,
        int thrower, PlayerHealth? striker)
    {
        var id = item.Id;
        if (inventory.SelectedBlockId != id || inventory.SelectedCount <= 0)
            return false;
        if (!creative && !inventory.ConsumeSelected())
            return false;
        var origin = eye + forward * 0.6f;
        var baseDamage = item.ThrowDamage ?? 0f;
        if (item.ThrowBolt is { } bolt)
        {
            _thrown.Add(new ThrownProjectile(id, origin, forward * bolt.Speed, baseDamage, 1f, bolt.GravityScale, bolt.LifeSeconds)
            {
                ThrowerId = thrower, Conjured = true, Striker = striker,
            });
            return true;
        }
        var velocity = ThrownProjectile.LaunchVelocity(forward, charge01, item.ThrowSpeedScale);
        if (item.Explosive is { } charge)
        {
            Light(new LitStick(id, charge, origin, velocity, charge.FuseSeconds) { ThrowerId = thrower, Owner = striker });
            return true;
        }
        _thrown.Add(new ThrownProjectile(id, origin, velocity, baseDamage, charge01) { ThrowerId = thrower });
        return true;
    }

    // An explosive leaves the hand lit (Item.Explosive). A client only shows its own until the server lists it
    private void Light(LitStick stick)
    {
        if (!_clientMode)
        {
            _world.Explosions.Throw(stick);
            return;
        }
        _newestStick = stick;
        _world.ClientMirror.Explosives.Predict(stick);
        _world.Sounds.PlayAt(SfxLibrary.FuseGroup, stick.Position);
    }

    /// <summary>Sets a loose <paramref name="itemId"/> flying from <paramref name="origin"/> at
    /// <paramref name="velocity"/> under <paramref name="gravityScale"/> of gravity, harmless and owned by no one: a
    /// scenario's <c>launch</c> step. It lands as a drop, like a throw, or burns down when it is an explosive.</summary>
    internal void Launch(ushort itemId, Vector3 origin, Vector3 velocity, float gravityScale)
    {
        if (ItemRegistry.TryGet(itemId)?.Explosive is { } charge)
            Light(new LitStick(itemId, charge, origin, velocity, charge.FuseSeconds));
        else
            _thrown.Add(new ThrownProjectile(itemId, origin, velocity, 0f, 0f, gravityScale));
    }

    /// <summary>Tags the newest cosmetic throw, with every arrow of its volley, with the sequence id of the
    /// <c>Throw</c> intent it predicted, so a refusal can find it (<see cref="DropRefusedThrow"/>). A connected client
    /// only.</summary>
    internal void TagNewestThrow(int seq)
    {
        if (_newestStick is { } stick)
        {
            stick.IntentSeq = seq;
            _newestStick = null;
            return;
        }
        if (!_clientMode || _thrown.Count == 0) return;
        var newest = _thrown[^1];
        newest.IntentSeq = seq;
        if (newest.Volley == null) return;
        foreach (var projectile in _thrown)
            if (projectile.Volley == newest.Volley) projectile.IntentSeq = seq;
    }

    /// <summary>Takes the cosmetic throw that predicted intent <paramref name="seq"/> out of the air: the server refused
    /// it, so no throw of it exists anywhere (the inventory snaps back with the server's answer).</summary>
    internal void DropRefusedThrow(int seq)
    {
        if (seq != 0) _thrown.RemoveAll(projectile => projectile.IntentSeq == seq);
        _world.ClientMirror.Explosives.DropRefused(seq);
    }

    /// <summary>
    /// Flies every thrown item: one that hits a mob deals its damage and shoves it away from where
    /// it was thrown from, one that comes to rest becomes a drop. A client's throws are cosmetic
    /// copies of the server's, so they only fly and vanish.
    /// </summary>
    internal void UpdateThrown(float deltaTime)
    {
        // A javelin stuck in a mob that died (or left) falls out of it
        if (!_clientMode) _dropManager.ReleaseOrphans(_mobs);
        for (var i = _thrown.Count - 1; i >= 0; i--)
        {
            var projectile = _thrown[i];
            var alive = projectile.Update(deltaTime, _chunkManager, _mobs, out var hit);
            if (hit != null)
            {
                CreatureDiscovery.NoteThrow(_world, projectile, hit);
                if (_clientMode)
                {
                    // The cosmetic copy's connect sparks where it stops on the mirrored mob
                    Strikes.SpawnHitSparks(hit, projectile.Origin, ItemRegistry.TryGet(projectile.ItemId), projectile.Position);
                }
                else if (GlancesOff(projectile, hit))
                {
                    Glance(projectile, hit);
                }
                else
                {
                    if (Strikes.StrikeMob(hit, projectile.Damage, projectile.Origin, projectile.Striker,
                            tool: ItemRegistry.TryGet(projectile.ItemId), at: projectile.Position)) PinStruck(projectile, hit);
                    LeaveInMob(projectile, hit);
                    if (projectile.Webs is { } webs) _world.TempWebs.String(hit.Position, webs);
                }
                _world.Swarms.TurnLoose(projectile, hit);
                _thrown.RemoveAt(i);
                continue;
            }

            if (alive) continue;
            ShudderStruckTrunk(projectile);
            _world.Swarms.TurnLoose(projectile, struck: null);
            if (!_clientMode)
            {
                StrikeCell(projectile);
                Land(projectile);
                if (projectile.Webs is { } webs) _world.TempWebs.String(projectile.Position, webs);
            }
            _thrown.RemoveAt(i);
        }
    }

    // The second arrow of a full draw in the same mob pins it where it stands: the shove of the two hits is taken off it
    private static void PinStruck(ThrownProjectile projectile, Mob hit)
    {
        if (projectile.Volley?.Pins(hit) is not { } pin || hit.IsDead) return;
        if (!HoldResistance.TryHold(hit, pin.Seconds, out var held)) return;
        var effect = StatusEffectRegistry.Require(pin.Effect);
        if (StatusEffects.Apply(hit, pin.Effect, held / effect.DurationSeconds))
            hit.Shove(projectile.Heading, 0f);
    }

    /// <summary>Whether <paramref name="projectile"/> does <paramref name="mob"/> nothing: a plain arrow on a body that
    /// is proof against them (<see cref="EntityType.ArrowProof"/>).</summary>
    internal static bool GlancesOff(ThrownProjectile projectile, Mob mob) => mob.Type.ArrowProof && projectile.IsPlainArrow;

    // The arrow springs back off the stone with a spark and a tick, and lies there to be picked up again
    private void Glance(ThrownProjectile projectile, Mob mob)
    {
        Strikes.Glance(mob, projectile.Origin);
        var back = -projectile.Heading * PlayerConfig.ArrowGlanceSpeed + new Vector3(0f, PlayerConfig.ArrowGlanceLift, 0f);
        _dropManager.SpawnAt(projectile.ItemId, projectile.Position, back, PlayerConfig.ThrownPickupDelaySeconds);
    }

    private static bool Sticks(ThrownProjectile projectile) => ItemRegistry.TryGet(projectile.ItemId)?.ThrowSticks == true;

    // A sticking throw that bit into tree wood shakes the canopy over it, as an axe hit does. Cosmetic: singleplayer and
    // a client's copy of the server's throw (which lands where the server's does), never a headless server
    private void ShudderStruckTrunk(ThrownProjectile projectile)
    {
        if (_leaves == null || !projectile.Landed || !Sticks(projectile)) return;
        if (!ThrownProjectile.TryStruckCell(projectile.Position, projectile.Heading, _chunkManager, out var struck)) return;
        if (!BlockType.IsTreeWood(_chunkManager.GetBlockGlobal((int)struck.X, (int)struck.Y, (int)struck.Z))) return;
        TreeShudder.ShakeCanopy(struck, _chunkManager, _leaves, _shudderCells, _shudderLeaves);
    }

    // A throw that struck terrain sounds like a blow on the block it hit, for everyone near, and is one to a wasps' nest
    private void StrikeCell(ThrownProjectile projectile)
    {
        if (!projectile.Landed
            || !ThrownProjectile.TryStruckCell(projectile.Position, projectile.Heading, _chunkManager, out var struck))
            return;
        var id = _chunkManager.GetBlockGlobal((int)struck.X, (int)struck.Y, (int)struck.Z);
        if (id == 0) return;
        _world.Sounds.PlayAt(SfxLibrary.HitGroupOf(id), projectile.Position);
        _world.Landmarks.WaspNests?.Hit(struck, id, projectile.Origin);
    }

    // A throw that came to rest: one that sticks stays in the terrain it hit, tip first; anything else (and a
    // sticking one that ran out of life in the air) becomes a loose drop
    private void Land(ThrownProjectile projectile)
    {
        if (projectile.Conjured) return;
        if (Sticks(projectile) && projectile.Landed)
            _dropManager.SpawnStuck(projectile.ItemId, projectile.Position, projectile.Heading,
                pickupDelaySeconds: PlayerConfig.ThrownPickupDelaySeconds);
        else
            _dropManager.SpawnAt(projectile.ItemId, projectile.Position, pickupDelaySeconds: PlayerConfig.ThrownPickupDelaySeconds);
    }

    // A sticking throw that struck a mob: it stays in the body until the mob dies, and falls at once when the
    // throw itself killed it. Anything else, and an arrow a bow shot, is spent on the hit.
    private void LeaveInMob(ThrownProjectile projectile, Mob hit)
    {
        if (!Sticks(projectile) || projectile.Shot) return;
        // A dummy never dies to give it back, so it falls at its foot
        if (hit.IsDead || hit.IsFixture)
            _dropManager.SpawnAt(projectile.ItemId, projectile.Position, pickupDelaySeconds: PlayerConfig.ThrownPickupDelaySeconds);
        else
            _dropManager.SpawnStuck(projectile.ItemId, projectile.Position, projectile.Heading, hit);
    }
}
