using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Look;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>The connected players' sessions: the join (hello), each PlayerState judged by the movement rules, the status ticks, the saves, unique names, the player list, leaving and the idle sweep, and the per-client status, correction and inventory senders the other components share. Main thread only.</summary>
internal sealed class PlayerSessions
{
    private readonly ServerState _state;
    private readonly ServerChat _chat;
    private readonly string _worldName;
    private readonly int _seed;

    private readonly SharedBreaks _breaks;

    private readonly List<ClientConnection> _idleScratch = [];
    internal Action<ClientConnection>? ClientRemoved;
    // The wire id the newest entity broadcast gave an animal, 0 for none
    internal Func<object?, int>? EntityIdOf;
    // Raised once a player is gone from the tables (their group sees them offline)
    internal Action<ServerPlayer>? PlayerLeft;

    internal PlayerSessions(ServerState state, ServerChat chat, string worldName, int seed)
    {
        _state = state;
        _chat = chat;
        _worldName = worldName;
        _seed = seed;
        _breaks = new SharedBreaks(state);
    }

    internal void Join(ClientConnection client, PacketReader reader)
    {
        // The whole hello is read before the player exists, so a broken one leaves nothing behind
        var requestedName = reader.ReadString();
        var look = PlayerLookCodec.Read(reader);
        // Unique among the players online, since the name keys the player's save file: two
        // clients both called "Player" must not load (and overwrite) the same inventory
        client.Name = UniqueName(PlayerNames.Sanitize(requestedName));
        client.Hello = true;
        _state.Pending.Remove(client);
        // The server camera stands at the world spawn and never follows the players, so every
        // joiner starts there, never wherever the players online have wandered.
        var joinSpawn = _state.JoinSpawn ??= _state.World.Camera.Position;
        var player = new ServerPlayer(client.Id, client.Name, joinSpawn)
        {
            LastStateAt = _state.Elapsed,
            IsOperator = _state.IsOperator(client.Name),
            Look = look,
        };
        // A returning player gets back their inventory and modes, and starts where they left
        var restored = player.Restore(ServerPlayerSaves.Load(_state.World.SaveStore, client.Name), _state.IsOperator(client.Name));
        // A tower conquered while this player was away leaves their map
        PlaceMarking.ForgetConquered(player.Inventory.TowerMarks, _state.World.Landmarks.Towers);
        var spawn = restored ? player.Position : joinSpawn;
        // A player with no saved respawn eye comes back where it first stood, like singleplayer's
        // first settled position; the teleport starts its fall tracking there
        player.RespawnEye ??= spawn;
        player.Teleport(spawn);
        _state.Clients[client.Id] = client;
        _state.Players[client.Id] = player;
        _state.PlayerList.Add(player);
        SendServerHello(client, spawn);
        ShareLooks(client, player);
        SendInventory(client, player);
        SendQuests(client, player);
        SendStudy(client, player);
        // Every chopped trunk and worn block, so its bite or cracks show and this player's mining counts on from it
        using (var damaged = new PacketWriter(NetMessage.BlockDamage))
        {
            BlockDamageCodec.Write(damaged, BlockDamageCodec.Snapshot(_state.World.GetChunkManager()));
            client.Send(damaged.ToArray());
        }
        // Every block on fire, so a player joining into a burning scene sees its flames
        var fires = new List<Simulation.Fire.FireChange>();
        _state.World.Fires.Snapshot(fires);
        for (var sent = 0; sent < fires.Count;)
        {
            using var burning = new PacketWriter(NetMessage.BlockFire);
            sent += BlockFireCodec.Write(burning, fires, sent);
            client.Send(burning.ToArray());
        }
        // A returning player's health (or death) is mirrored at once
        SendPlayerStatus(client, player);
        BroadcastPlayerList();
        _chat.BroadcastSystem($"{client.Name} joined the game");
        Log.WriteLine($"net: {client.Name} (#{client.Id}) joined from {client.Remote}");
    }

    internal void OnPlayerState(ClientConnection client, PacketReader reader)
    {
        var position = reader.ReadVector3();
        var yaw = reader.ReadFloat();
        var pitch = reader.ReadFloat();
        var flags = reader.ReadByte();
        // The newest PlayerCorrection the client has applied: until it acks the newest one
        // it was sent, its states still carry the positions the correction undid
        var correctionAck = reader.ReadInt();
        // The ledge hold the client reports (LedgeClimb.ToWire): judged against the player's gear and the cells
        var ledge = reader.ReadByte();
        // The stamina of the mount it steers, which its client simulates (NaN on foot or behind another rider)
        var mountStamina = reader.ReadFloat();
        var mountExhausted = reader.ReadByte() != 0;
        // The grappling hook the client reports (GrappleClaim): judged before the move it was made with
        var grapple = GrappleNetCodec.Read(reader);
        // Whether the client's glider is open (GlideClaim): judged by the move it was made with
        var gliding = reader.ReadByte() != 0;
        if (_state.Players.TryGetValue(client.Id, out var current))
        {
            if (current.Riding && !_state.World.Railway.Riding.HoldsRider(current.Id, out _))
                _state.World.Rides.ReportStamina(current.Id, mountStamina, mountExhausted);
            // The client's creative bit (its C toggle) is only a request: this server
            // grants it to everyone while it allows creative, otherwise to its operators
            // only, and flight only with it. Granted first, so this very state's move is
            // judged under the flight it was made in.
            var requested = (NetPlayerFlags)flags;
            current.Creative = _state.IsOperator(client.Name) && requested.HasFlag(NetPlayerFlags.Creative);
            current.Flying = current.Creative && requested.HasFlag(NetPlayerFlags.Flying);
            current.Yaw = yaw;
            current.Pitch = pitch;
            current.Flags = flags;
            current.LedgeReport = ledge;
            var hook = current.WornGrapple;
            if (!current.Grapple.Judge(grapple, _state.Elapsed, current.Position, hook, _state.World.GetChunkManager(),
                    out var letGo))
            {
                using var refused = new PacketWriter(NetMessage.GrappleRefused);
                client.Send(refused.ToArray());
            }
            // A body let go of a rope may fling up as high as the rope could have swung it
            if (letGo) current.Movement.GrantLift(GrappleClaim.ReleaseLift(hook));
            var previousEye = current.Position;
            var gap = _state.Elapsed - current.LastStateAt;

            // A dead player stays where it died until it respawns, whatever its client
            // simulated meanwhile, and a corrected one where it was snapped to until its
            // client acks the correction; the look, flags and modes are still recorded.
            if (!current.IsDead && current.AcceptsStatePosition(correctionAck))
            {
                // A teleport-scale move is clamped toward the report at the speed cap, so a
                // burst of fast states converges instead of freezing the player at a stale
                // point; an illegal one (into a solid cell, a climb or hover without flight)
                // is rejected and the client snapped back (MovementRules). The timestamp
                // always advances, so refused states cannot accumulate time until a
                // teleport fits.
                var chunks = _state.World.GetChunkManager();
                // A body standing on a platform mob (a sky jellyfish's bell) is held by it
                var platforms = _state.World.Mobs;
                // A rider is judged as its mount (Rides, MountMoveRules), which moves under it
                Vector3 accepted;
                // A cart rider sits where its cart is: the server's own seat, whatever the client reported
                current.Movement.NoteJumpApexScale(current.Effects.Ward.JumpFactor * current.GearJumpFactor,
                    current.Effects.Ward.GravityFactor);
                var verdict = _state.World.Railway.Riding.HoldsRider(current.Id, out var seat)
                    ? Seat(seat, out accepted)
                    : current.Riding
                    ? _state.World.Rides.JudgeState(current, position, yaw, (float)gap, chunks, out accepted)
                    : MovementRules.Judge(current.Position, position, gap, current.Flying, chunks,
                        current.Movement, out accepted, airJumps: current.AirJumps, platforms,
                        slowFactor: Math.Min(current.Effects.MoveFactor, current.Status.Exposure.MoveFactor), gearFactor: current.Inventory.Equipment.Stats.MoveFactor,
                        ledge: current.LedgeClaimed, grapple: current.Grapple.Anchor, grappleReach: hook?.Reach ?? 0f);
                current.Position = accepted;
                // The client holds its body again: the server's own gravity lets go
                current.StaleFallSpeed = 0f;
                // Judged before the fall is observed, which an open glider holds
                JudgeGlide(client, current, gliding, gap, previousEye, chunks);
                switch (verdict)
                {
                    case MoveVerdict.Rejected:
                        // Once per correction: the states that follow are ignored until
                        // the client acks it
                        Log.Warn($"net: corrected an illegal move from {client.Name} (#{client.Id})");
                        current.ResetFall();
                        SendPlayerCorrection(client, current.IssueCorrection(), accepted);
                        break;
                    case MoveVerdict.Clamped:
                        Log.Warn($"net: clamped a move from {client.Name} (#{client.Id})");
                        PressOnLanding(current, current.ObserveAcceptedState(chunks, gap, platforms));
                        break;
                    default:
                        PressOnLanding(current, current.ObserveAcceptedState(chunks, gap, platforms));
                        break;
                }
                if (verdict != MoveVerdict.Rejected)
                    BreakSwumPads(current, previousEye, chunks);
            }
            else
                JudgeGlide(client, current, gliding, gap, previousEye, _state.World.GetChunkManager());
            current.LastStateAt = _state.Elapsed;
            // Between intents the context stands where the player does (a pour bound to
            // the player follows it)
            current.Aim(current.Position, current.Forward);
            // A refused request is answered once, so the client stops acting on modes it
            // does not have
            if (current.ShouldReportModes(requested))
                SendPlayerStatus(client, current);
        }
    }

    // Judges the glider a state reports by the move it was accepted with; a refused one is told to its client, which folds it
    private void JudgeGlide(ClientConnection client, ServerPlayer player, bool reported, double gap, Vector3 from,
        ChunkManager chunks)
    {
        var inWater = PlayerBodyProbe.IsKnown(player.Position, chunks) && PlayerBodyProbe.InWater(player.Position, chunks);
        if (player.Glide.Judge(reported, _state.Elapsed, gap, from, player.Position, inWater,
                player.WornGlider?.Info.Glide, player.Status.Health))
            return;
        using var refused = new PacketWriter(NetMessage.GlideRefused);
        client.Send(refused.ToArray());
    }

    private static MoveVerdict Seat(Vector3 seat, out Vector3 accepted)
    {
        accepted = seat;
        return MoveVerdict.Accepted;
    }

    /// <summary>The lily pads <paramref name="player"/>'s accepted move from <paramref name="previousEye"/> swam through
    /// break (<see cref="Interaction.Players.PlayerActions.BreakSwumPads"/>); the cell edits reach every client like any break.</summary>
    private void BreakSwumPads(ServerPlayer player, Vector3 previousEye, ChunkManager chunks)
    {
        if (player.IsDead || player.Flying || !PlayerBodyProbe.IsKnown(player.Position, chunks)) return;
        _state.World.Actions.BreakSwumPads(player.Context, previousEye, player.Position, PlayerBodyProbe.InWater(player.Position, chunks),
            ((NetPlayerFlags)player.Flags & NetPlayerFlags.Sprinting) != 0);
    }

    /// <summary>A landing of <paramref name="player"/> after a drop of <paramref name="landedDrop"/> blocks (see
    /// <see cref="ServerPlayer.ObserveAcceptedState"/>; 0 when the state landed nothing) works a bellows it came down
    /// on and is heard by the players near (<see cref="LandingSfx"/>; the lander's own client plays its own).</summary>
    private void PressOnLanding(ServerPlayer player, float landedDrop)
    {
        if (landedDrop <= 0f) return;
        var feet = player.Position with { Y = player.Position.Y - Camera.EyeHeight };
        _state.World.Stations.PressBellows(feet, PlayerPhysics.PlayerRadius, landedDrop);
        _state.World.Landmarks.TrampleEggSacs(player.Context, feet, landedDrop);
        LandingSfx.Sound(_state.World.Sounds, _state.World.GetChunkManager(), _state.World.Mobs, feet,
            PlayerPhysics.PlayerRadius, landedDrop, exceptPlayerId: player.Id);
    }

    /// <summary>
    /// Tells <paramref name="player"/> its server-owned status: the granted modes, the
    /// health, whether it is dead, the knockback queued since the last status (handed over and
    /// cleared here, zero when none), the air and the mana. Clears <see cref="ServerPlayer.StatusDirty"/>.
    /// </summary>
    internal static void SendPlayerStatus(ClientConnection client, ServerPlayer player)
    {
        player.TakePendingKnockback(out var knockback, out var lift);
        using var writer = new PacketWriter(NetMessage.PlayerStatus);
        PlayerStatusCodec.Write(writer,
            new PlayerStatusData(player.GrantedModes, player.Status.Health, player.IsDead, knockback, lift, player.Status.Breath.NetStep,
                player.Status.Mana.NetMana, player.Status.Mana.Max, player.Status.Effects.Mask, player.EyeCaveBiome,
                player.IsOperator, player.TakePendingGuardBlocks(), player.EyeSurfaceBiome, player.Status.Exposure.NetHeat,
                player.Status.Exposure.NetCold, player.Status.Exposure.ColdHits,
                player.IsDead
                    ? DeathMessages.For(player.Name, player.Status.LastSource, player.Status.LastKiller)
                    : "", player.EyeCaveGlow, player.EyeInBambooForest));
        client.Send(writer.ToArray());
        player.StatusDirty = false;
    }

    /// <summary>
    /// Tells <paramref name="client"/> to snap its camera to <paramref name="eye"/>, numbered
    /// <paramref name="seq"/> (<see cref="ServerPlayer.IssueCorrection"/>) so its later states can
    /// ack it, and to turn it to <paramref name="yaw"/> unless that is NaN.
    /// </summary>
    internal static void SendPlayerCorrection(ClientConnection client, int seq, Vector3 eye, float yaw = float.NaN)
    {
        using var writer = new PacketWriter(NetMessage.PlayerCorrection);
        writer.Write(seq);
        writer.Write(eye);
        writer.Write(yaw);
        client.Send(writer.ToArray());
    }

    // Tells a joining player everyone's look and everyone else theirs, ahead of the first player list with the new player
    // in it, so nobody is ever drawn in the default look first
    private void ShareLooks(ClientConnection client, ServerPlayer joined)
    {
        var present = new Dictionary<int, PlayerLook>();
        foreach (var player in _state.PlayerList)
            if (player != joined) present[player.Id] = player.Look;
        if (present.Count == 0) return;
        client.Send(LooksFrame(present));
        _state.Broadcast(LooksFrame(new Dictionary<int, PlayerLook> { [joined.Id] = joined.Look }), exceptPlayer: joined.Id);
    }

    private static byte[] LooksFrame(Dictionary<int, PlayerLook> looks)
    {
        using var writer = new PacketWriter(NetMessage.PlayerLooks);
        PlayerLookCodec.WriteAll(writer, looks);
        return writer.ToArray();
    }

    private void SendServerHello(ClientConnection client, Vector3 spawn)
    {
        using var writer = new PacketWriter(NetMessage.ServerHello);
        writer.Write(NetFraming.ProtocolVersion);
        writer.Write(client.Id);
        writer.Write(_worldName);
        writer.Write(_seed);
        writer.Write(_state.World.Clock.LightingTime);
        writer.Write(spawn);
        WireIds.WriteTables(writer);
        client.Send(writer.ToArray());
    }

    /// <summary>
    /// Drops every connection, hello'd or still pending, that sent nothing for
    /// <see cref="NetworkConfig.NetIdleTimeoutSeconds"/>: a peer that vanished without a
    /// FIN, or one that connected and never said hello. Runs about once a second.
    /// </summary>
    internal void SweepIdleConnections()
    {
        var now = Environment.TickCount64;
        var limitMs = (long)(NetworkConfig.NetIdleTimeoutSeconds * 1000.0);
        _idleScratch.Clear();
        foreach (var client in _state.Clients.Values)
            if (now - client.LastInboundAt > limitMs)
                _idleScratch.Add(client);
        foreach (var client in _state.Pending)
            if (now - client.LastInboundAt > limitMs)
                _idleScratch.Add(client);

        foreach (var client in _idleScratch)
        {
            Log.Warn($"net: dropping {client.Name} (#{client.Id}) from {client.Remote}: idle for {NetworkConfig.NetIdleTimeoutSeconds:0} s");
            client.Close();
            RemoveClient(client);
        }
        _idleScratch.Clear();
    }

    /// <summary>Sends <paramref name="player"/>'s whole inventory to its own client, and only to it,
    /// tagged with the newest intent it reflects.</summary>
    internal static void SendInventory(ClientConnection client, ServerPlayer player)
    {
        player.InventoryChanged = false;
        using var writer = new PacketWriter(NetMessage.InventoryState);
        writer.Write(player.LastSeq);
        writer.WriteBytes(InventoryNetCodec.Encode(player.Inventory.Export()));
        client.Send(writer.ToArray());
    }

    /// <summary>Sends <paramref name="player"/>'s whole quest progress to its own client, and only to it.</summary>
    private static void SendQuests(ClientConnection client, ServerPlayer player)
    {
        player.Quests.Changed = false;
        using var writer = new PacketWriter(NetMessage.QuestState);
        writer.WriteBytes(QuestStateCodec.Encode(player.Quests.Export()));
        client.Send(writer.ToArray());
    }

    /// <summary>Sends <paramref name="player"/>'s whole study of the new magic to its own client, and only to it.</summary>
    private static void SendStudy(ClientConnection client, ServerPlayer player)
    {
        player.StudyDirty = false;
        player.StudySentVersion = player.Inventory.Arcana.Version;
        using var writer = new PacketWriter(NetMessage.ArcanaStudy);
        writer.WriteBytes(ArcanaStudyCodec.Encode(player.Inventory.Arcana.Export()));
        client.Send(writer.ToArray());
    }

    /// <summary>A player's study changed since its last snapshot, or it asked for a scan or a rename: send it a fresh one.</summary>
    internal void SendChangedStudies()
    {
        foreach (var player in _state.PlayerList)
        {
            if (!_state.Clients.TryGetValue(player.Id, out var client)) continue;
            // The news of a first cast goes ahead of the study that holds it
            foreach (var key in player.Discoveries)
            {
                using var writer = new PacketWriter(NetMessage.SpellDiscovered);
                writer.Write(key);
                client.Send(writer.ToArray());
            }
            player.Discoveries.Clear();
            if (player.StudyDirty || player.StudySentVersion != player.Inventory.Arcana.Version)
                SendStudy(client, player);
        }
    }

    /// <summary>A <see cref="NetMessage.ArcanaRename"/>: the player's own name for a spell its study discovered
    /// (<see cref="Magic.Arcana.ArcanaStudy.Rename"/> refuses the rest); the study goes back either way.</summary>
    internal void OnSpellRename(ClientConnection client, PacketReader reader)
    {
        var (key, name) = ArcanaStudyCodec.ReadRename(reader);
        if (!_state.Players.TryGetValue(client.Id, out var player)) return;
        player.Inventory.Arcana.Rename(key, name);
        player.StudyDirty = true;
    }

    // A gain, craft, break, place or kill moved a player's quests since its last snapshot: send that
    // player a fresh one (the client toasts what it newly completes)
    internal void SendChangedQuests()
    {
        foreach (var player in _state.PlayerList)
        {
            if (player.Quests.Changed && _state.Clients.TryGetValue(player.Id, out var client))
                SendQuests(client, player);
        }
    }

    // A pickup (or anything else the world credited) changed a player's inventory since its last
    // snapshot: send that player a fresh one.
    internal void SendChangedInventories()
    {
        foreach (var player in _state.PlayerList)
        {
            if (player.InventoryChanged && _state.Clients.TryGetValue(player.Id, out var client))
                SendInventory(client, player);
        }
    }

    // What each player collected or was given since the last pump, for that player's own HUD. After the inventories, so
    // the client knows the slot an icon flies to
    internal void SendOwnPickups()
    {
        foreach (var player in _state.PlayerList)
        {
            if (player.Pickups.Count == 0) continue;
            if (_state.Clients.TryGetValue(player.Id, out var client))
            {
                using var writer = new PacketWriter(NetMessage.OwnPickups);
                PickupNoteCodec.Write(writer, player.Pickups);
                client.Send(writer.ToArray());
            }
            player.ClearPickups();
        }
    }

    // The toasts the world raised for a player since the last pump (a map's read), each its own message
    internal void SendToasts()
    {
        foreach (var player in _state.PlayerList)
        {
            if (player.Toasts.Count == 0) continue;
            if (!_state.Clients.TryGetValue(player.Id, out var client))
            {
                player.Toasts.Clear();
                continue;
            }
            while (player.Toasts.TryDequeue(out var text))
            {
                using var writer = new PacketWriter(NetMessage.Toast);
                writer.Write(text);
                client.Send(writer.ToArray());
            }
        }
    }

    // Every player's per-tick status (lava, the damage flash), then a fresh status to each one whose
    // status changed since its last, whether here or by a mob hit or a fall during the frame
    internal void TickPlayers(double deltaTime)
    {
        var chunks = _state.World.GetChunkManager();
        var platforms = _state.World.Mobs;
        var climateSky = ClimateSurroundings.SkyOf(_state.World);
        var climateFires = ClimateSurroundings.FiresOf(_state.World);
        foreach (var player in _state.PlayerList)
        {
            ApplyStaleGravity(player, deltaTime, chunks, platforms);
            player.TickStatus((float)deltaTime, chunks, _state.World.Stations.Campfires, climateSky, climateFires, _state.World.Fires);
            // A held break swings on for the others at its hit pace (its client sends only the start and the end)
            if (player.Breaking.TakeSwing(_state.Elapsed))
            {
                player.NoteAction(NetPlayerAction.Punch);
                _breaks.Landed(player);
            }
            // The players near hear a blow land and a death; the hurt player's own client plays its own
            if (SfxLibrary.PlayerDamageGroup(player.SoundedHealth, player.Status.Health) is { } damageSound)
                _state.World.Sounds.PlayAt(damageSound, player.Position, player.Id);
            player.SoundedHealth = player.Status.Health;
            // ...and a blow the guard turned, in the guarding item's sound (its own client plays its own from the status)
            if (player.GuardBlockUnheard && player.Status.Guard.Profile is { } guard)
                _state.World.Sounds.PlayAt(guard.Sound, player.Position, player.Id);
            player.GuardBlockUnheard = false;
            // A death is announced in the chat once, and re-armed by the respawn
            if (player.Status.IsDead && !player.DeathAnnounced)
            {
                player.DeathAnnounced = true;
                _chat.BroadcastSystem(DeathMessages.For(player.Name, player.Status.LastSource,
                    player.Status.LastKiller));
            }
            else if (!player.Status.IsDead)
            {
                player.DeathAnnounced = false;
            }
            if (player.StatusDirty && _state.Clients.TryGetValue(player.Id, out var client))
                SendPlayerStatus(client, player);
        }
    }

    // A body whose client stopped reporting falls under the server's own gravity (StaleStateGravity): the fall is tracked
    // like a reported one (its landing hurts and works a bellows), and the client is snapped to where it came down
    private void ApplyStaleGravity(ServerPlayer player, double deltaTime, ChunkManager chunks, IReadOnlyList<Mob> platforms)
    {
        if (!StaleStateGravity.Applies(player, _state.Elapsed, chunks, platforms))
        {
            player.StaleFallSpeed = 0f;
            return;
        }
        var fallSpeed = player.StaleFallSpeed;
        player.Position = StaleStateGravity.Step(player.Position, ref fallSpeed, (float)deltaTime, chunks, out var landed);
        // Under an open glider it comes down no faster than the glider sinks
        player.StaleFallSpeed = player.Glide.IsOpen && player.WornGlider?.Info.Glide is { } wing
            ? MathF.Min(fallSpeed, wing.Sink) : fallSpeed;
        PressOnLanding(player, player.ObserveAcceptedState(chunks, deltaTime, platforms));
        if (landed && _state.Clients.TryGetValue(player.Id, out var client))
            SendPlayerCorrection(client, player.IssueCorrection(), player.Position);
    }

    // Queues every connected player's file (nothing without a save store)
    internal void SaveAllPlayers()
    {
        foreach (var player in _state.PlayerList)
            ServerPlayerSaves.Save(_state.World.SaveStore, player, _state.World.Rides.StandingEye(player));
    }

    /// <summary>
    /// <paramref name="requested"/>, or <paramref name="requested"/> (cut to fit <see cref="PlayerNames.MaxLength"/>) followed
    /// by the smallest n &gt;= 2 whose save slug no player online has, so two connected players never share a save file.
    /// The names come from each client's own setting (<see cref="PlayerNames"/>), so a suffix only marks a clash.
    /// </summary>
    private string UniqueName(string requested)
    {
        var name = requested;
        for (var n = 2; SlugTaken(name); n++)
        {
            var suffix = n.ToString();
            name = requested[..Math.Min(requested.Length, PlayerNames.MaxLength - suffix.Length)] + suffix;
        }
        return name;
    }

    private bool SlugTaken(string name)
    {
        var slug = WorldNames.Slug(name);
        foreach (var player in _state.PlayerList)
            if (string.Equals(WorldNames.Slug(player.Name), slug, StringComparison.Ordinal))
                return true;
        return false;
    }

    private static void WriteFill(PacketWriter writer, float fill01) => writer.Write((byte)MathF.Round(fill01 * byte.MaxValue));

    internal void BroadcastPlayerList()
    {
        using var writer = new PacketWriter(NetMessage.PlayerList);
        writer.Write(_state.Players.Count);
        Span<ushort> worn = stackalloc ushort[VoxelEngine.Player.ArmorLook.IdCount];
        foreach (var (id, player) in _state.Players)
        {
            writer.Write(id);
            writer.Write(player.Name);
            writer.Write(player.Position);
            writer.Write(player.Yaw);
            writer.Write(player.Pitch);
            writer.Write(player.Flags);
            writer.Write((byte)player.LastAction);
            writer.Write(player.ActionSeq);
            VoxelEngine.Player.ArmorLook.From(player.Inventory.Equipment).CopyTo(worn);
            foreach (var piece in worn) writer.WriteId(piece);
            writer.WriteId(player.Inventory.HeldItem?.Id ?? 0);
            writer.Write(!player.IsDead && VoxelEngine.Simulation.Lanterns.LanternManager.EmitsFrom(player.Inventory, offhand: false));
            writer.WriteId(player.Inventory.OffhandUsable ? player.Inventory.OffhandItem?.Id ?? 0 : (ushort)0);
            writer.Write(!player.IsDead && VoxelEngine.Simulation.Lanterns.LanternManager.EmitsFrom(player.Inventory, offhand: true));
            // The others lay a dead player's body down until the respawn
            writer.Write(player.IsDead);
            // Its active status effects, which the others tint it with and shed the particles of
            writer.Write(player.Effects.Mask);
            // The bait on its held rod's hook, which the others hang on its dangling line
            writer.WriteId(RodBait.Of(RodBait.HeldRod(player.Inventory)).BaitId);
            // The molten metal in its held crucible and how full it is, which the others draw in the bowl in its hand
            CrucibleInventory.TryHeld(player.Inventory, out var held, out var molten01);
            writer.WriteMaterial(held.MostMoltenMaterial);
            WriteFill(writer, molten01);
            CrucibleInventory.TryOffhand(player.Inventory, out var offhand, out var offhand01);
            writer.WriteMaterial(offhand.MostMoltenMaterial);
            WriteFill(writer, offhand01);
            // The mold its crucible is pouring into, which the others see it bring the crucible down over and pour into
            var pour = _state.World.Stations.Casting.FlowingCellOf(player.Context);
            writer.Write(pour.HasValue);
            if (pour is { } cell)
                StationNetCodec.WriteCell(writer, cell.X, cell.Y, cell.Z);
            // Its ledge hold and how far up it the body is, which the others pose it by
            writer.Write(player.LedgeClaimed ? player.LedgeReport : (byte)0);
            // What its staff shows: the spell it has ready and the channel it holds, which the others draw from its
            // staff's tip every frame. A channel nothing renews any more (the staff put away, a death, a lost
            // release) ends here.
            player.Context.Channel.Tick(player.Inventory, player.IsDead, _state.Elapsed);
            // So does a charge that can no longer be held: its orbs go out for everyone
            player.Context.Charge.Tick(player.Inventory, player.IsDead, player.Status.Health, _state.Elapsed);
            StaffLookCodec.Write(writer, StaffLook.Of(player.Inventory, player.Context.Channel,
                player.Context.Charge.Look(_state.Elapsed)));
            // Its grappling hook, which the others draw with its rope and the arm along it
            GrappleNetCodec.Write(writer, player.Grapple.Look);
            // Which hook it threw, whose look and rope the others draw (0 while none is out)
            writer.WriteId(player.Grapple.Look.IsOut ? player.Inventory.Equipment.GrappleItem?.Id ?? 0 : (ushort)0);
            // The glider it holds open, which the others draw over it (0 for none)
            writer.WriteId(player.Glide.IsOpen ? player.WornGlider?.Id ?? 0 : (ushort)0);
            // The tap hole its sap extractor drains, which the others see it hold the tool to and latex drip from
            var tap = _state.World.Stations.Taps.FlowingHoleOf(player.Context);
            writer.Write(tap.HasValue);
            if (tap is { } hole)
            {
                StationNetCodec.WriteCell(writer, hole.X, hole.Y, hole.Z);
                writer.Write((byte)hole.Face);
            }
            // The animal it is milking, under the id the entity broadcast gave it (0 for none)
            writer.Write(EntityIdOf?.Invoke(_state.World.Stations.Milkings.FlowingAnimalOf(player.Context)) ?? 0);
        }
        _state.Broadcast(writer.ToArray());
    }

    internal void RemoveClient(ClientConnection client)
    {
        client.Close();
        client.Removed = true;
        ClientRemoved?.Invoke(client);
        _state.Pending.Remove(client);
        if (!_state.Clients.Remove(client.Id))
            return;
        // A rider leaving is stood beside its mount first, so it is saved on the ground and the mount is free
        _state.World.Rides.Dismount(client.Id, leaving: true);
        _state.World.Railway.Forget(client.Id);
        if (_state.Players.Remove(client.Id, out var player))
        {
            _state.PlayerList.Remove(player);
            // Anything bound to the player (a pour from its crucible) pauses from here on
            player.Context.Present = false;
            player.Breaking.Reset();
            ServerPlayerSaves.Save(_state.World.SaveStore, player);
            PlayerLeft?.Invoke(player);
        }
        _chat.BroadcastSystem($"{client.Name} left the game");
        BroadcastPlayerList();
        Log.WriteLine($"net: {client.Name} (#{client.Id}) disconnected");
    }

}
