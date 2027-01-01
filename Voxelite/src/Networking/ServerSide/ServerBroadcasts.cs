using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Juice;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>The world state the server broadcasts to every client: the journaled cell writes (BlockChanges), the live entities under stable ids, the station block entities, the day clock and the world sounds (to the players near each). Main thread only, except <see cref="OnCellWritten"/>, which only enqueues.</summary>
internal sealed class ServerBroadcasts
{
    private readonly ServerState _state;

    // Long-lived, coalesced cell changes the server's own simulation produced (explosions, fluid
    // flow, decay, felling), drained and broadcast in batches.
    private readonly ConcurrentQueue<NetCellChange> _cellJournal = new();
    private readonly Dictionary<(int X, int Y, int Z), (ushort Id, byte State)> _cellCoalesce = new();
    private readonly List<NetCellChange> _cellResolved = [];
    private readonly List<NetCellChange> _cellsFor = [];
    private const int MaxCellChangesPerBroadcast = 8192;

    // Stable network ids for the live mobs and drops, keyed by object identity (reference equality).
    private readonly Dictionary<object, int> _entityIds = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _entitySeen = new(ReferenceEqualityComparer.Instance);
    private readonly List<object> _entityStale = [];
    private int _nextEntityId = 1;

    // One player's share of the queued world sounds, rebuilt per player
    private readonly List<SoundEvent> _soundsFor = [];
    private readonly List<SpellFx> _spellFxFor = [];
    private readonly List<SpellBodyView> _spellBodiesFor = [];
    private readonly List<PickupFx> _pickupFxFor = [];
    private readonly List<Blast> _blastsFor = [];
    private readonly List<SwarmView> _swarmsFor = [];

    internal ServerBroadcasts(ServerState state)
    {
        _state = state;
    }

    internal void BroadcastTime()
    {
        using var writer = new PacketWriter(NetMessage.TimeSync);
        writer.Write(_state.World.Clock.LightingTime);
        // The weather rides the day clock (protocol 108, the mist since 139): global, slow, and the client eases toward it
        var weather = _state.World.WeatherNow;
        writer.Write(weather.Cloudiness);
        writer.Write(weather.Precipitation);
        writer.Write(weather.Storm);
        writer.Write(weather.Mist);
        _state.Broadcast(writer.ToArray());
    }

    /// <summary>
    /// Broadcasts every live mob, drop, primed block, lit stick, falling block and projectile (<see cref="NetMessage.EntityList"/>),
    /// each under a stable id by object identity. What burns and the falling cubes are drawn by clients as
    /// display-only mirrors; only this world ticks them, sets them off and lands them.
    /// </summary>
    // A tamed animal's bond for the wire: its flags, its owner and each seat's rider as connected player ids (0 offline or
    // none), its saddles and a mount's stamina
    private NetBond BondOf(Mob mob)
    {
        if (mob is not Entities.Wildlife.Animal { Bond: { } bond }) return default;
        var ownerId = bond.Owner.Length == 0 ? Entities.Taming.TameBond.SharedOwnerId : 0;
        if (ownerId == 0)
            foreach (var player in _state.Players.Values)
                if (player.Name == bond.Owner)
                {
                    ownerId = player.Id;
                    break;
                }
        var animal = (Entities.Wildlife.Animal)mob;
        var seats = animal.Type.Mount?.SeatCount ?? 0;
        var riders = new int[seats];
        for (var i = 0; i < seats; i++) riders[i] = bond.RiderAt(i);
        var stamina = animal.Stamina;
        var flags = (byte)(bond.NetFlags | (stamina?.IsExhausted == true ? Entities.Taming.TameBond.ExhaustedBit : 0));
        return new NetBond(flags, ownerId, (byte)bond.Saddles, riders, stamina?.Fraction ?? 1f, bond.Owner,
            animal.Milk?.Share ?? 1f, bond.ChestId);
    }

    internal void BroadcastEntities()
    {
        var mobs = _state.World.Mobs;
        var drops = _state.World.Drops;
        var primed = _state.World.Explosions.Primed;
        var sticks = _state.World.Explosions.Sticks;
        var falling = _state.World.Falling;
        var projectiles = _state.World.Projectiles;
        var lures = _state.World.Fishing.Lures;
        var quicksand = _state.World.Populations.Quicksand;
        _entitySeen.Clear();

        using var writer = new PacketWriter(NetMessage.EntityList);
        // A sandworm also sends its body segments, and the point it will surface at (or lays its set piece out from) while
        // it has one, and a Magma Elemental, a garden boss or a pharaoh its live ground marks: entries sharing its id
        var wormExtras = 0;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is MagmaElemental marked) wormExtras += marked.Marks.Count;
            if (mobs[i] is GardenBoss rooted) wormExtras += rooted.Marks.Count;
            if (mobs[i] is Pharaoh risen) wormExtras += risen.Marks.Count;
            if (mobs[i] is not Sandworm worm) continue;
            wormExtras += worm.Chain.Count - 1;
            if (worm.SendsSurfacePoint) wormExtras++;
        }
        writer.Write(mobs.Count + wormExtras + drops.Count + primed.Count + sticks.Count + falling.Count + projectiles.Count + lures.Count
                     + quicksand.Count);
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            var kind = mob switch
            {
                Slime => NetEntityKind.Slime,
                Hellbrute => NetEntityKind.Hellbrute,
                Cinderwitch => NetEntityKind.Cinderwitch,
                Galeraptor => NetEntityKind.Galeraptor,
                Cloudgolem => NetEntityKind.Cloudgolem,
                Sandworm => NetEntityKind.Sandworm,
                Skeleton => NetEntityKind.Skeleton,
                SkeletonKing => NetEntityKind.SkeletonKing,
                Shardling => NetEntityKind.Shardling,
                Sporeling => NetEntityKind.Sporeling,
                Magmaborn => NetEntityKind.Magmaborn,
                Spider { Kind: SpiderKind.Broodmother } => NetEntityKind.SpiderBroodmother,
                Spider { Kind: SpiderKind.Spiderling } => NetEntityKind.Spiderling,
                Spider => NetEntityKind.Spider,
                Scorpion => NetEntityKind.Scorpion,
                CinderKnight => NetEntityKind.CinderKnight,
                Ashcaller => NetEntityKind.Ashcaller,
                MagmaElemental => NetEntityKind.MagmaElemental,
                Mummy => NetEntityKind.Mummy,
                Pharaoh => NetEntityKind.Pharaoh,
                Animal animal => NetEntity.KindOf(animal.Kind),
                Goblin { IsChieftain: true } => NetEntityKind.GoblinChieftain,
                TrainingDummy => NetEntityKind.TrainingDummy,
                WokenStatue => NetEntityKind.WokenStatue,
                Thornling => NetEntityKind.Thornling,
                SpitterBloom => NetEntityKind.SpitterBloom,
                MossBoar => NetEntityKind.MossBoar,
                DriftSpore => NetEntityKind.DriftSpore,
                OldBloom => NetEntityKind.OldBloom,
                AntleredOne => NetEntityKind.AntleredOne,
                ForestEnt => NetEntityKind.ForestEnt,
                _ => NetEntityKind.Goblin,
            };
            // The int field is a goblin's ammo, a slime's size and a realm mob's attack count (NetEntity)
            var ammo = mob switch
            {
                Goblin goblin => goblin.Ammo,
                Slime slime => slime.Size,
                RealmMob realm => realm.AttackCount,
                Sandworm worm => (int)worm.Phase,
                TrainingDummy dummy => dummy.TotalDamage,
                _ => 0,
            };
            // The item field is a goblin's torch count (and its dormant bit), a skeleton's role and outfit, a cave mob's tier (a crawler's
            // with the face it clings to above it), a wild animal's posture, the Skeleton King's phase, a galeraptor's
            // phase, a garden mob's hiding and pose or a sandworm's last blow (0 for the rest); every entry ends with a status-effect mask (NetEntity.Effects), a mob's own
            ushort itemField = mob switch
            {
                Goblin goblin => goblin.NetItemField,
                Skeleton skeleton => Skeleton.PackLook(skeleton.Role, skeleton.Outfit),
                SkeletonKing king => king.PackNet(),
                CrawlerMob crawler => crawler.PackStance(),
                MagmaElemental elemental => elemental.PackNet(),
                Mummy mummy => mummy.PackNet(),
                Pharaoh pharaoh => pharaoh.PackNet(),
                CaveMob cave => (byte)cave.Tier,
                Animal animal => animal.NetPosture,
                Galeraptor raptor => raptor.PackNet(),
                TrainingDummy dummy => dummy.NetSway,
                GardenMob garden => garden.PackNet(),
                GardenBoss garden => garden.PackNet(),
                Sandworm worm => worm.PackBlow(),
                _ => 0,
            };
            // A dummy is always whole, so its health field carries the number on its sign
            var health = mob is TrainingDummy { Meter: var meter }
                ? (int)MathF.Round(MathF.Min(meter.Dps, NetEntity.DpsMax) * NetEntity.DpsSteps)
                : mob.Health;
            // The Old Bloom never moves: its velocity field carries its hearts
            var vector = mob is GardenBoss hearted ? hearted.NetVector : mob.Velocity;
            NetEntityCodec.Write(writer, new NetEntity(kind, IdFor(mob), mob.Position, mob.Facing, health, ammo,
                itemField, vector, mob.Effects.Mask, Danger: RegionDanger.Pack(mob.CarriedTier, mob.IsChampion, mob.Trait),
                Guard: mob.Guard?.NetFlags ?? 0, Bond: BondOf(mob)));
            if (mob is MagmaElemental boss)
                foreach (var mark in boss.Marks)
                    NetEntityCodec.Write(writer, NetMagmaMark.Pack(IdFor(mob), mark));
            if (mob is GardenBoss striking)
                foreach (var mark in striking.Marks)
                    NetEntityCodec.Write(writer, NetGardenMark.Pack(IdFor(mob), mark));
            if (mob is Pharaoh fighting)
                foreach (var mark in fighting.Marks)
                    NetEntityCodec.Write(writer, NetPharaohMark.Pack(IdFor(mob), mark));
            if (mob is not Sandworm sandworm) continue;
            for (var s = 1; s < sandworm.Chain.Count; s++)
                NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.SandwormSegment, IdFor(mob), sandworm.Chain[s], 0f,
                    0, s, 0, Vector3.Zero));
            if (sandworm.SendsSurfacePoint)
                NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.SandwormTarget, IdFor(mob), sandworm.SurfacePoint,
                    sandworm.SurfaceYaw, (int)MathF.Round(sandworm.Telegraph * 1000f), 0, 0,
                    sandworm.AimPoint - sandworm.SurfacePoint));
        }

        for (var i = 0; i < drops.Count; i++)
        {
            var drop = drops[i];
            // A stuck drop sends what it is stuck in and, in the velocity field, the heading of its tip; one a pet carries
            // goes as a loose drop moving with the pet
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.Drop, IdFor(drop), drop.Position, 0f, drop.Count,
                (int)(drop.IsCarried ? DropStick.None : drop.Stick), drop.BlockId,
                drop.IsStuck ? drop.StuckHeading : drop.IsCarried ? drop.Host!.Velocity : drop.Velocity, Instance: drop.Instance == null ? null
                    : VoxelEngine.UI.InventoryPanel.InventorySaveCodec.ExportInstance(drop.Instance, new List<string>())));
        }

        // The fuse travels in milliseconds in the two int fields, so the client's flash and swell follow the server's
        // fuse, and the reach of the charge in the yaw field, which tells it how full a barrel is
        for (var i = 0; i < primed.Count; i++)
        {
            var block = primed[i];
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.PrimedBlock, IdFor(block), block.Position, block.Charge.Radius,
                (int)MathF.Round(block.FuseRemaining * 1000f), (int)MathF.Round(block.FuseDuration * 1000f), block.BlockId,
                block.Velocity));
        }

        for (var i = 0; i < sticks.Count; i++)
        {
            var stick = sticks[i];
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.LitStick, IdFor(stick), stick.Position, 0f,
                (int)MathF.Round(stick.FuseRemaining * 1000f), stick.ThrowerId, stick.ItemId, stick.Velocity));
        }

        for (var i = 0; i < falling.Count; i++)
        {
            var block = falling[i];
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.FallingBlock, IdFor(block), block.Position, 0f, 0,
                0, block.BlockId, block.Velocity));
        }

        // Every projectile in flight, which a client flies on along its velocity between snapshots: the yaw field carries
        // its gravity share, so the copy arcs alike, and the health field its flags and its draw (PackShot)
        for (var i = 0; i < projectiles.Count; i++)
        {
            var projectile = projectiles[i];
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.Projectile, IdFor(projectile), projectile.Position,
                projectile.GravityScale, NetEntity.PackShot(projectile.Critical, projectile.Draw), projectile.ThrowerId,
                projectile.ItemId, projectile.Velocity));
        }

        // Every cast lure, which every client draws on its angler's line: whether it floats and whether a fish has it ride
        // the health field, the angler the ammo field and the bait the item field
        for (var i = 0; i < lures.Count; i++)
        {
            var lure = lures[i];
            var flags = (lure.InWater ? NetEntity.NetLureFloating : 0) | (lure.IsBitten ? NetEntity.NetLureBitten : 0);
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.Lure, IdFor(lure), lure.Position, 0f, flags,
                lure.OwnerId, lure.BaitId, lure.Velocity));
        }

        // The pools a sandworm left have no body of its own to be told apart by: a client takes the whole list each time
        for (var i = 0; i < quicksand.Count; i++)
            NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.Quicksand, i, quicksand[i].Center, 0f,
                (int)MathF.Round(quicksand[i].Left * 1000f), (int)quicksand[i].Kind, 0, Vector3.Zero));

        _state.Broadcast(writer.ToArray());
        PruneEntityIds();
    }

    /// <summary>The wire id <paramref name="entity"/> went out under in the newest entity broadcast, 0 for none.</summary>
    internal int KnownIdOf(object? entity) => entity == null ? 0 : _entityIds.GetValueOrDefault(entity);

    private int IdFor(object entity)
    {
        _entitySeen.Add(entity);
        if (_entityIds.TryGetValue(entity, out var id))
            return id;
        id = _nextEntityId++;
        _entityIds[entity] = id;
        return id;
    }

    private void PruneEntityIds()
    {
        _entityStale.Clear();
        foreach (var key in _entityIds.Keys)
            if (!_entitySeen.Contains(key))
                _entityStale.Add(key);
        foreach (var key in _entityStale)
            _entityIds.Remove(key);
    }

    /// <summary>
    /// Sends each player the world sounds queued since the last pump (<see cref="World.Sounds"/>) that it is within
    /// earshot of and not excepted from (a sound its own client already predicted), then forgets them.
    /// </summary>
    internal void BroadcastSounds()
    {
        var sounds = _state.World.Sounds;
        if (sounds.Pending.Count == 0) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            SoundEventCodec.SelectFor(sounds.Pending, player.Id, player.Position, _soundsFor);
            if (_soundsFor.Count == 0) continue;
            using var writer = new PacketWriter(NetMessage.SoundEvents);
            SoundEventCodec.Write(writer, _soundsFor);
            client.Send(writer.ToArray());
        }
        sounds.ClearPending();
    }

    /// <summary>
    /// Sends each player the spell effects queued since the last pump (<see cref="World.SpellFx"/>) that happened
    /// near it and that its own client did not already predict, then forgets them.
    /// </summary>
    internal void BroadcastSpellFx()
    {
        var effects = _state.World.SpellFx;
        if (effects.Pending.Count == 0) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            SpellFxCodec.SelectFor(effects.Pending, player.Id, player.Position, _spellFxFor);
            if (_spellFxFor.Count == 0) continue;
            using var writer = new PacketWriter(NetMessage.SpellFx);
            SpellFxCodec.Write(writer, _spellFxFor);
            client.Send(writer.ToArray());
        }
        effects.ClearPending();
    }

    /// <summary>
    /// Sends each player the spell bodies in flight near it (<see cref="CircleCaster.Board"/>), the whole list, when
    /// the simulation posted a new one: while any body flies, and once more when the last is gone.
    /// </summary>
    internal void BroadcastSpellBodies()
    {
        var board = _state.World.Circles.Board;
        if (!board.TakeDirty()) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            SpellBodiesCodec.SelectFor(board.Views, player.Position, _spellBodiesFor);
            using var writer = new PacketWriter(NetMessage.SpellBodies);
            SpellBodiesCodec.Write(writer, _spellBodiesFor);
            client.Send(writer.ToArray());
        }
    }

    /// <summary>Sends each player the called swarms near it, the whole list, when the board says it is time
    /// (<see cref="SwarmBoard.TakeDue"/>).</summary>
    internal void BroadcastSwarms()
    {
        var board = _state.World.Swarms.Board;
        if (!board.TakeDue()) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            SwarmsCodec.SelectFor(board.Views, player.Position, _swarmsFor);
            using var writer = new PacketWriter(NetMessage.Swarms);
            SwarmsCodec.Write(writer, _swarmsFor);
            client.Send(writer.ToArray());
        }
    }

    /// <summary>
    /// Sends each player the drops collected near it since the last pump (<see cref="Simulation.DropPickup.PendingFx"/>),
    /// its own pickups included, since a client never predicts one, then forgets them.
    /// </summary>
    internal void BroadcastPickups()
    {
        var pickup = _state.World.Pickup;
        if (pickup.PendingFx.Count == 0) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            PickupFxCodec.SelectFor(pickup.PendingFx, player.Position, _pickupFxFor);
            if (_pickupFxFor.Count == 0) continue;
            using var writer = new PacketWriter(NetMessage.PickupFx);
            PickupFxCodec.Write(writer, _pickupFxFor);
            client.Send(writer.ToArray());
        }
        pickup.ClearPendingFx();
    }

    /// <summary>Sends each player the blasts since the last pump it is near enough to feel
    /// (<see cref="Particles.ExplosiveEffects.Pending"/>), then forgets them.</summary>
    internal void BroadcastBlasts()
    {
        var effects = _state.World.ExplosiveEffects;
        if (effects.Pending.Count == 0) return;
        foreach (var (id, client) in _state.Clients)
        {
            if (!_state.Players.TryGetValue(id, out var player)) continue;
            BlastCodec.SelectFor(effects.Pending, player.Position, _blastsFor);
            if (_blastsFor.Count == 0) continue;
            using var writer = new PacketWriter(NetMessage.Blasts);
            BlastCodec.Write(writer, _blastsFor);
            client.Send(writer.ToArray());
        }
        effects.ClearPending();
    }

    /// <summary>
    /// Sends every client the trees felled since the last pump, each run there as a cosmetic fall; called after
    /// <see cref="DrainCellJournal"/>, so the cells a fell took are already gone on the client when its copy starts.
    /// </summary>
    internal void BroadcastFells()
    {
        var fells = _state.World.Edits.PendingFells;
        if (fells.Count == 0) return;
        foreach (var fell in fells)
        {
            using var writer = new PacketWriter(NetMessage.TreeFelled);
            TreeFellCodec.Write(writer, fell);
            _state.Broadcast(writer.ToArray());
        }
        fells.Clear();
    }

    private readonly List<Simulation.Fire.FireChange> _fireChanges = [];

    /// <summary>
    /// Sends every client the blocks that caught fire or stopped burning since the last pump; called after
    /// <see cref="DrainCellJournal"/>, so a burnt block is already gone on the client when its fire ends there.
    /// </summary>
    internal void BroadcastFires()
    {
        _state.World.Fires.DrainJournal(_fireChanges);
        for (var sent = 0; sent < _fireChanges.Count;)
        {
            using var writer = new PacketWriter(NetMessage.BlockFire);
            sent += BlockFireCodec.Write(writer, _fireChanges, sent);
            _state.Broadcast(writer.ToArray());
        }
    }

    internal void OnCellWritten(int x, int y, int z, ushort id, byte state) =>
        _cellJournal.Enqueue(new NetCellChange(x, y, z, id, state));

    /// <summary>
    /// Sends every campfire, quern, kiln and cast mold the server runs, which the clients draw
    /// in place of their own, to each client that is due it (<see cref="StationFeed"/>) and whose connection keeps up.
    /// It goes out even with none (a few dozen bytes), since it is also what undoes a client's station prediction the
    /// server refused.
    /// </summary>
    internal void BroadcastStations()
    {
        using var writer = new PacketWriter(NetMessage.StationState);
        _state.World.Stations.WriteTo(writer);
        var snapshot = writer.ToArray();
        foreach (var client in _state.Clients.Values)
        {
            // One left out here gets the newest snapshot once its connection caught up
            if (client.WaitingBytes >= NetworkConfig.NetBulkQueueBytes || !client.Stations.IsDue(snapshot, _state.Elapsed))
                continue;
            client.Send(snapshot);
            client.Stations.Sent(snapshot, _state.Elapsed);
        }
    }

    // Coalesces this frame's journaled writes by cell (the last write wins) and sends each client one
    // BlockChanges batch of those in chunks it holds; a burst past the cap leaves the rest for the next frame.
    internal void DrainCellJournal()
    {
        if (_cellJournal.IsEmpty)
            return;

        _cellCoalesce.Clear();
        var drained = 0;
        while (drained < MaxCellChangesPerBroadcast && _cellJournal.TryDequeue(out var change))
        {
            _cellCoalesce[(change.X, change.Y, change.Z)] = (change.Id, change.State);
            drained++;
        }

        if (_cellCoalesce.Count == 0)
            return;

        _cellResolved.Clear();
        var chunks = _state.World.GetChunkManager();
        var crumbles = _state.World.Particles.Crumbles;
        foreach (var (cell, value) in _cellCoalesce)
            _cellResolved.Add(new NetCellChange(cell.X, cell.Y, cell.Z, value.Id,
                WireCellState.Resolve(cell.X, cell.Y, cell.Z, value.Id, value.State),
                chunks.IsPlacedSiteLocked(value.Id, cell.X, cell.Y, cell.Z), crumbles.TakeBroken(cell.X, cell.Y, cell.Z)));
        _cellCoalesce.Clear();
        // Nothing left to send: a cell still noted was never written
        if (_cellJournal.IsEmpty) crumbles.ForgetBroken();

        foreach (var client in _state.Clients.Values)
            SendCellChanges(client);
    }

    private void SendCellChanges(ClientConnection client)
    {
        _cellsFor.Clear();
        foreach (var change in _cellResolved)
            if (client.Chunks.MayHold(change.X >> Chunk.SizeShift, change.Y >> Chunk.SizeShift, change.Z >> Chunk.SizeShift))
                _cellsFor.Add(change);
        if (_cellsFor.Count == 0) return;

        using var writer = new PacketWriter(NetMessage.BlockChanges);
        writer.Write(_cellsFor.Count);
        foreach (var change in _cellsFor)
            NetCellChangeCodec.Write(writer, change);
        client.Send(writer.ToArray());
    }
}
