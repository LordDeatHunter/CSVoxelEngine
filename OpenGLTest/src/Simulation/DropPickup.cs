using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation;

/// <summary>
/// The per-frame drop pickup: who may collect drops this tick (the local player, or every connected
/// player on a server, plus the goblins scavenging flint), the drop update itself, crediting what was
/// collected, the pickup sound and sparkle (<see cref="PickupSparkle"/>; a server queues each pickup as a
/// <see cref="PickupFx"/> for the players near it instead, <see cref="PendingFx"/>), and the "Inventory full"
/// warning. Owned by <see cref="World"/>, which runs <see cref="Update"/> inside its entity update; main thread only.
/// </summary>
internal sealed class DropPickup
{
    private readonly World _world;
    private readonly DropManager _dropManager;
    private readonly ChunkManager _chunkManager;
    private readonly GoblinManager? _goblins;
    private readonly FireParticleSystem _fire;
    private readonly bool _serverMode;
    private readonly bool _clientMode;

    private Camera Camera => _world.Camera;
    private Inventory Inventory => _world.Inventory;
    private HudToast Toast => _world.Toast;
    private IReadOnlyList<ServerPlayer> ServerPlayers => _world.ServerPlayers;

    internal DropPickup(World world, DropManager dropManager, ChunkManager chunkManager, GoblinManager? goblins,
        FireParticleSystem fire, bool serverMode, bool clientMode)
    {
        _world = world;
        _dropManager = dropManager;
        _chunkManager = chunkManager;
        _goblins = goblins;
        _fire = fire;
        _serverMode = serverMode;
        _clientMode = clientMode;
        _canAcceptDrop = Inventory.CanAccept;
        _pendingFx = serverMode ? [] : null;
    }

    // Inventory is assigned in its own initializer and never replaced, so the method group is the
    // same closed delegate every frame; passing `Inventory.CanAccept` inline at the DropManager call
    // allocated a fresh one per frame (PERF_TODO C7).
    private readonly Func<ushort, bool> _canAcceptDrop;

    // Scratch for the server's per-player pickup, rebuilt each frame from ServerPlayers
    private readonly List<DropCollector> _dropCollectors = [];

    // A server's pickups since the last broadcast (see PendingFx); null off a server
    private readonly List<PickupFx>? _pendingFx;

    /// <summary>The pickups a server made since the last <see cref="ClearPendingFx"/>, which its broadcast sends to
    /// the players near each (always empty off a server).</summary>
    internal IReadOnlyList<PickupFx> PendingFx => (IReadOnlyList<PickupFx>?)_pendingFx ?? [];

    /// <summary>Forgets the queued pickups once the server has sent them.</summary>
    internal void ClearPendingFx() => _pendingFx?.Clear();

    /// <summary>Plays a pickup a server reported (another player's or this client's own): its sparkle and its sound,
    /// heard from where the drop was.</summary>
    internal void Play(PickupFx fx)
    {
        PickupSparkle.Burst(_fire, Seen(fx));
        _world.Sounds.PlayAt(SfxLibrary.PickupGroup, fx.Position);
    }

    /// <summary>Shows the local player's own pickup on the HUD: the feed's row, the icon flying to its hotbar slot and a
    /// first find's toast. A client is told of its pickups by the server.</summary>
    internal void ShowOwn(PickupNote note)
    {
        if (note.Position is { } from)
            _world.HotbarPops.Flying.Spawn(note.ItemId, from, FlySlot(note.ItemId));
        _world.PickupFeed.Record(note.ItemId, note.Count, note.Total);
        if (note.First)
            Toast.Show($"New: {Inventory.DisplayName(note.ItemId)}");
    }

    // Where this player sees a pickup sparkle: one at its own chest (its own pickup) moves ahead along the level
    // facing in first person, where the drop dropped out of view, rather than under the camera
    private PickupFx Seen(PickupFx fx)
    {
        var lead = JuiceConfig.PickupGlintOwnLead * (1f - Camera.ShoulderBlend);
        var flat = Camera.Forward with { Y = 0f };
        if (lead <= 0f || flat.LengthSquared() < 1e-6f
            || Vector3.DistanceSquared(fx.Position, Camera.Position) > JuiceConfig.PickupGlintOwnRadius * JuiceConfig.PickupGlintOwnRadius)
            return fx;
        return fx with { Position = fx.Position + Vector3.Normalize(flat) * lead };
    }

    // Whether a drop in reach was refused last frame, so the "Inventory full" warning fires on
    // the transition into the blocked state only
    private bool _pickupBlocked;

    /// <summary>Credits one collected drop. A creative player's pickup passes <paramref name="autoEquip"/> false, so
    /// its hotbar stays as it was set up. False, changing nothing, when the pool is full.</summary>
    internal static bool Credit(Inventory inventory, ushort id, ItemStack? instance, bool autoEquip = true) =>
        instance != null ? inventory.AddInstance(instance, autoEquip) : inventory.Add(id, autoEquip: autoEquip);

    private void ReturnRefused(int index, ushort id, Vector3 position)
    {
        if (_dropManager.CollectedInstances[index] is { } stack) _dropManager.SpawnInstance(stack, position);
        else _dropManager.SpawnAt(id, position, Vector3.Zero);
    }

    // The hotbar slot a collected item's icon flies to: the first slot showing it, else the selected one
    private int FlySlot(ushort id)
    {
        for (var slot = 0; slot < Inventory.SlotCount; slot++)
            if (Inventory.IdAt(slot) == id) return slot;
        return Inventory.SelectedIndex;
    }

    // Whether Collected entry i starts a drop: a merged stack reports one entry per item, all at one spot, and
    // sparkles once
    private bool FirstOfDrop(int i) => i == 0 || _dropManager.Collected[i - 1] != _dropManager.Collected[i]
                                                || _dropManager.CollectedAt[i - 1] != _dropManager.CollectedAt[i];

    private PickupFx FxOf(int i) => new(_dropManager.Collected[i],
        Rarities.Of(_dropManager.Collected[i], _dropManager.CollectedInstances[i]), _dropManager.CollectedAt[i]);

    private void Queue(PickupFx fx)
    {
        if (_pendingFx!.Count < NetworkConfig.NetPickupFxPerBroadcast) _pendingFx.Add(fx);
    }

    /// <summary>How far a player wearing <paramref name="equipment"/> attracts drops from: wider with the magnet ability.</summary>
    private static float RangeFor(Equipment equipment) => equipment.Has(GearAbility.Magnet)
        ? DropManager.PickupRange * GearConfig.MagnetRangeFactor
        : DropManager.PickupRange;

    /// <summary>Runs this tick's drop pickup: gathers the collectors, updates the drops and credits what they collected.</summary>
    internal void Update(double deltaTime)
    {
        // Drops collected this tick land in the inventory pools. A full pool ignores the
        // drop (it is never attracted), and an id with no pool is discarded. The collectors are
        // the local player (singleplayer and a client), or every connected player on a server
        // (which has no player of its own), plus every goblin with ammo room, which scavenges
        // flint off the ground as its own ammo.
        _dropCollectors.Clear();
        if (_serverMode)
        {
            var players = ServerPlayers;
            foreach (var serverPlayer in players)
                _dropCollectors.Add(new DropCollector(serverPlayer.Position, serverPlayer.CanAcceptDrop,
                    RangeFor(serverPlayer.Inventory.Equipment)));
        }
        else
        {
            _dropCollectors.Add(new DropCollector(Camera.Position, _canAcceptDrop, RangeFor(Inventory.Equipment)));
        }

        // A client's goblins are mirrors whose ammo is the server's (EntityList): never scavenge
        var goblinCollectors = _dropCollectors.Count;
        if (!_clientMode)
            _goblins?.AppendCollectors(_dropCollectors);
        // Merging and expiry are the authoritative side's: a client's drops mirror the server's stacks
        if (!_clientMode) _dropManager.MergeAndExpire((float)deltaTime);
        _dropManager.Update((float)deltaTime, _dropCollectors, _chunkManager);

        var pickedUp = false;
        var collected = _dropManager.Collected;
        var collectors = _dropManager.CollectedBy;
        var collectedAt = _dropManager.CollectedAt;
        for (var i = 0; !_clientMode && i < collected.Length; i++)
        {
            if (collectors[i] >= goblinCollectors)
            {
                if (!_goblins!.AwardScavenged(collectors[i] - goblinCollectors, collected[i]))
                    ReturnRefused(i, collected[i], collectedAt[i]);
                continue;
            }

            if (_serverMode)
            {
                var player = ServerPlayers[collectors[i]];
                var first = !player.Inventory.Knows(collected[i]);
                if (Credit(player.Inventory, collected[i], _dropManager.CollectedInstances[i], autoEquip: !player.Creative))
                {
                    player.InventoryChanged = true;
                    player.NotePickup(new PickupNote(collected[i], 1, player.Inventory.CountFor(collected[i]), first, collectedAt[i]));
                    if (FirstOfDrop(i)) Queue(FxOf(i));
                }
                else ReturnRefused(i, collected[i], collectedAt[i]);
                continue;
            }

            // Add marks the id obtained, so whether it is a first find is read before
            var known = Inventory.Knows(collected[i]);
            var added = Credit(Inventory, collected[i], _dropManager.CollectedInstances[i], autoEquip: !Camera.IsCreative);
            if (!added) ReturnRefused(i, collected[i], collectedAt[i]);
            pickedUp |= added;
            if (added)
            {
                ShowOwn(new PickupNote(collected[i], 1, Inventory.CountFor(collected[i]), !known, collectedAt[i]));
                if (FirstOfDrop(i)) PickupSparkle.Burst(_fire, Seen(FxOf(i)));
            }
        }

        if (pickedUp)
            _world.Sounds.Play(SfxLibrary.PickupGroup);

        // A drop in reach the pool refuses warns "Inventory full" once, and stays silent until
        // there is room again (the transition, not the state)
        var blocked = !_serverMode && _dropManager.PickupBlocked;
        if (blocked && !_pickupBlocked)
            Toast.Show("Inventory full");
        _pickupBlocked = blocked;
    }
}
