using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Player;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.WorkStations;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>Replays a player's intents (breaks, placements, uses, throws, attacks, casts, work station hits and picks, waystone trips, respawns and inventory actions) through the singleplayer rules and answers each one in order: the authoritative cells around a world intent's target, the inventory when it could change or was refused, then the result. Also refuses the retired raw block edit. Main thread only.</summary>
internal sealed class IntentReplay
{
    private readonly ServerState _state;
    private readonly WaystoneSessions _waystones;
    private readonly SharedBreaks _breaks;

    // Scratch for one correction's cells
    private readonly List<NetCellChange> _correctionScratch = [];

    internal IntentReplay(ServerState state, WaystoneSessions waystones)
    {
        _state = state;
        _waystones = waystones;
        _breaks = new SharedBreaks(state);
    }

    internal void OnBlockEdit(ClientConnection client, PacketReader reader)
    {
        // Retired: a client never writes a cell. The edit is refused whatever it names, and
        // a cell in reach is answered with its authoritative state.
        var x = reader.ReadInt();
        var y = reader.ReadInt();
        var z = reader.ReadInt();
        reader.ReadByte();
        reader.ReadByte();
        Log.Warn($"net: refused a raw block edit from {client.Name} (#{client.Id})");
        if (_state.Players.TryGetValue(client.Id, out var player)
            && NetValidation.InEditReach(player.Position, x, y, z, NetworkConfig.NetMaxEditReachBlocks))
            SendCellCorrection(client, player.LastSeq, x, y, z, radius: 0);
    }

    internal void OnWorldIntent(ClientConnection client, PacketReader reader)
    {
        var intent = WorldIntentCodec.Read(reader, out var seq);
        if (_state.Players.TryGetValue(client.Id, out var player))
            HandleWorldIntent(client, player, seq, intent);
    }

    internal void OnInventoryRequest(ClientConnection client, PacketReader reader)
    {
        var seq = reader.ReadInt();
        var intent = InventoryIntentCodec.Read(reader);
        if (!_state.Players.TryGetValue(client.Id, out var player))
            return;
        // Replayed against this player's own inventory only, and only when it is newer than
        // everything the player sent before. A Q-drop leaves from the player's eye along
        // their look, never from the server's own camera (which stands at the world spawn).
        var accepted = player.AcceptSeq(seq);
        if (accepted)
        {
            switch (intent.Action)
            {
                case NetInventoryAction.DropSelected:
                case NetInventoryAction.DropAllSelected:
                    accepted = _state.World.Throws.ThrowSelected(intent.Action == NetInventoryAction.DropAllSelected,
                        player.Position, player.Forward, player.Inventory);
                    break;
                case NetInventoryAction.DropItem:
                    accepted = (intent.IsTool ? intent.Id > 0 : BlockTables.IsAssignedId(intent.Id))
                               && _state.World.Throws.ThrowItem(intent.IsTool ? (ushort)0 : (ushort)intent.Id,
                                   intent.IsTool ? intent.Id : 0, intent.Count, player.Position, player.Forward, player.Inventory);
                    break;
                case NetInventoryAction.CreativeQuest:
                    accepted = InventoryIntentRules.ApplyQuest(player.Quests, intent, player.Creative);
                    break;
                default:
                    // A station-made craft is judged by the stations round the player in the server's own world
                    if (intent.Action == NetInventoryAction.Craft)
                        _state.World.Interactions.Upgrades.RefreshNear(player.Inventory, player.Position);
                    accepted = InventoryIntentRules.Apply(player.Inventory, intent, player.Creative);
                    if (accepted && intent.Action == NetInventoryAction.BindCircle) player.Quests.OnCircleBound();
                    break;
            }
        }

        // Always, accepted or not: the snapshot is the truth the client's optimistic copy
        // snaps back to when the server refused what it did.
        PlayerSessions.SendInventory(client, player);
        SendIntentResult(client, seq, accepted);
    }

    /// <summary>
    /// Judges and applies one world intent for <paramref name="player"/>, then answers it: the
    /// authoritative cells around its target when it could edit cells (in reach of the player),
    /// the inventory when it could change it or was refused, and its result, in that order.
    /// A dead player is judged before every other rule: only a respawn is accepted, however far
    /// its eye drifted, and anything else is refused.
    /// </summary>
    private void HandleWorldIntent(ClientConnection client, ServerPlayer player, int seq, in WorldIntent intent)
    {
        var accepted = player.AcceptSeq(seq)
                       && (player.IsDead
                           ? intent.Kind == NetIntentKind.Respawn && RespawnFor(client, player)
                           : ApplyWorldIntent(client, player, intent));
        if (intent.EditsCells && intent.HasCell
            && NetValidation.InEditReach(player.Position, intent.X, intent.Y, intent.Z, NetworkConfig.NetMaxEditReachBlocks))
            SendCellCorrection(client, seq, intent.X, intent.Y, intent.Z,
                radius: ReachesAWheel(player, intent) ? WheelShape.Reach : 1);
        if (intent.PredictsInventory || !accepted)
            PlayerSessions.SendInventory(client, player);
        SendIntentResult(client, seq, accepted);
    }

    /// <summary>
    /// The rules every world intent of a living player passes before the world replays it: the
    /// world is playing, the intent was aimed from (near) where the player is, and an edit fits the
    /// player's edit rate (a cast draws from it too, as a spam cap; its own pace is the player's
    /// <see cref="ServerPlayer.Casting"/>). A living player has nothing to respawn from, so its
    /// respawn is refused.
    /// </summary>
    private bool ApplyWorldIntent(ClientConnection client, ServerPlayer player, in WorldIntent intent)
    {
        if (intent.Kind == NetIntentKind.Respawn)
            return false;
        if (!_state.World.IsPlaying)
            return false;
        if (!NetValidation.EyeWithin(player.Position, intent.Eye, NetworkConfig.NetMaxIntentEyeDriftBlocks))
            return false;
        if (intent.IsRateLimited && !player.EditLimiter.TryTake(_state.Elapsed))
            return false;
        // Both hands are on a ledge or an open glider: nothing that needs one goes through. The client tells a grab and a
        // let-go at once (ClientSession), ahead of any click, so a click from before or after is judged as it was made
        if (player.HandsTaken && NeedsAHand(intent))
            return false;
        // A player in a scene only leaves it or lets go of what it held; one in none has nothing to skip
        if (player.InScene ? !MayActInScene(intent) : intent.Kind == NetIntentKind.SceneSkip)
            return false;

        player.Aim(intent.Eye, intent.Direction);
        var context = player.Context;
        // Other clients see the swing even when the hit itself is refused.
        switch (intent.Kind)
        {
            // A break swings on for the others until it completes or is given up
            case NetIntentKind.BreakStart:
                player.NoteAction(NetPlayerAction.MineStart);
                break;
            case NetIntentKind.BreakComplete:
            case NetIntentKind.BreakAbort:
                player.NoteAction(NetPlayerAction.MineEnd);
                break;
            case NetIntentKind.Hammer:
            case NetIntentKind.StumpHit:
                player.NoteAction(NetPlayerAction.Punch);
                break;
            case NetIntentKind.Throw:
                player.NoteAction(ThrowAction.OffhandThrows(context.Inventory) ? NetPlayerAction.ThrowOffhand : NetPlayerAction.Throw);
                break;
            // A whip's lash was shown as it was let go (HeavyChargeFor)
            case NetIntentKind.Attack when intent.Attack != NetAttackKind.WhipLash:
                player.NoteAction(NetAttacks.ActionOf(intent.Attack));
                break;
            case NetIntentKind.Shoot:
                player.NoteAction(intent.Charge > 0f ? NetPlayerAction.BowRelease : NetPlayerAction.BowLowered);
                break;
            // A cast swings the rod over for the others
            case NetIntentKind.FishCast:
                player.NoteAction(NetPlayerAction.Throw);
                break;
        }
        switch (intent.Kind)
        {
            case NetIntentKind.BreakStart:
                return StartBreak(player, intent);
            case NetIntentKind.BreakComplete:
                return CompleteBreak(player, intent);
            case NetIntentKind.BreakAbort:
                return AbortBreak(player, intent);
            case NetIntentKind.UseCharge:
                return UseChargeFor(player, intent);
            case NetIntentKind.HeavyCharge:
                return HeavyChargeFor(player, intent);
            case NetIntentKind.Place:
                return PlaceFor(player, intent);
            case NetIntentKind.PlaceSite:
                return PlaceSiteFor(player, intent);
            case NetIntentKind.Use:
            {
                // The right-click chain short of its placement fallback: a click the client did
                // not place with never places here either. A waystone it claimed is discovered
                // here, for this player, and its client told what to show. The button is held
                // from here until the client's UseRelease, which a crucible's pour runs on.
                context.UseHeld = true;
                var used = _state.World.RightClick.TryUseSelected(World.InteractionReach, context, out var outcome, allowPlace: false);
                // Other clients see the swing on the arm that used it
                if (used && outcome is RightClickOutcome.Station or RightClickOutcome.ItemUse or RightClickOutcome.Site)
                    player.NoteAction(_state.World.RightClick.LastUseOffhand ? NetPlayerAction.PunchOffhand : NetPlayerAction.Punch);
                if (outcome == RightClickOutcome.Waystone)
                {
                    var cell = _state.World.RightClick.LastWaystoneCell;
                    _waystones.OnActivated(client, player, ((int)cell.X, (int)cell.Y, (int)cell.Z));
                }
                return used;
            }
            case NetIntentKind.Throw:
                return _state.World.Throws.ThrowFor(context, intent.Charge);
            // A lowered draw shoots nothing and is accepted; a release the bow, the ammo or the charge refuses is not
            case NetIntentKind.Shoot:
                return intent.Charge <= 0f || _state.World.Throws.ShootFor(context, intent.Charge, intent.Slot != 0);
            case NetIntentKind.Attack:
                return AttackFor(player, intent);
            case NetIntentKind.Cast:
                return CastFor(player, intent, 0f, intent.OnSelf);
            case NetIntentKind.ChargeStart:
                return ChargeFor(player, intent);
            // The hold is timed here, on the server's clock, forgiven the same jitter a cast's pace is
            case NetIntentKind.ChargeRelease:
            {
                var onSelf = context.Charge.OnSelf;
                return context.Charge.Slot == intent.Slot && CastFor(player, intent, SpellCharge.LevelOf(
                    context.Charge.Release(_state.Elapsed) + NetworkConfig.NetCastSlackSeconds), onSelf);
            }
            case NetIntentKind.Dodge:
                return DodgeFor(player, intent);
            // Cosmetic: the others see the poof only from a player whose worn gear grants an air jump
            case NetIntentKind.AirJump:
                if (player.Flying || player.AirJumps == 0) return false;
                player.NoteAction(NetPlayerAction.AirJump);
                return true;
            case NetIntentKind.Hammer:
                return HammerFor(player, intent);
            case NetIntentKind.StumpHit:
                return AimsAt(player, intent, out _)
                    && _state.World.RightClick.Stump.TryHit(intent.Cell, split: Mining.IsAxe(player.Inventory.HeldItem));
            case NetIntentKind.Reap:
                return ReapFor(player, intent);
            case NetIntentKind.Waystone:
                return _waystones.TripFor(player, intent);
            case NetIntentKind.Forge:
                return ForgeFor(player, intent);
            case NetIntentKind.SelectMetal:
                return SmelteryInteractions.HandOpensMetalList(player.Inventory) && AimsAt(player, intent, out _)
                    && _state.World.Interactions.Smeltery.Select(intent.Cell, intent.Material);
            case NetIntentKind.SideConfig:
                return SideConfigFor(player, intent);
            case NetIntentKind.FishCast:
                return _state.World.Fishing.Cast(context, intent.Charge, _state.World.GetChunkManager());
            case NetIntentKind.FishReel:
                return _state.World.Fishing.Reel(context);
            case NetIntentKind.FishInput:
                _state.World.Fishing.SetInput(player.Id, (intent.Slot & WorldIntent.FishLeftBit) != 0,
                    (intent.Slot & WorldIntent.FishRightBit) != 0);
                return true;
            case NetIntentKind.FishBait:
                return RodBaiting.Apply(player.Inventory, intent.Recipe);
            // The button let go: a pour into a mold, a held channel and a charge that is not cast stop with it
            case NetIntentKind.UseRelease:
                context.UseHeld = false;
                context.Channel.Stop();
                context.Charge.Drop();
                return true;
            // Off the mount, stood beside it; the client stands itself on the same spot
            case NetIntentKind.Dismount:
                return _state.World.Railway.Riding.Leave(player.Id) || _state.World.Rides.Dismount(player.Id);
            case NetIntentKind.MountRam:
                return _state.World.Rides.RamAsked(player.Id);
            case NetIntentKind.RailStrike:
                player.NoteAction(NetPlayerAction.Punch);
                return intent.Material != 0
                    ? _state.World.Railway.HitTrack(context, intent.Slot, intent.Charge) is not TrackBlow.None
                    : _state.World.Railway.Hit(context, intent.Slot, intent.Direction);
            case NetIntentKind.RailTurn:
                _state.World.Railway.Clicks.Turn(context, intent.Slot);
                return true;
            case NetIntentKind.HookStrike:
                return player.WornGrapple is { Strike: not null } hook && player.Grapple.TryStrike(_state.Elapsed)
                       && HookStrikes.ForPlayer(_state.World, context, hook);
            case NetIntentKind.SceneSkip:
                _state.World.Stage.Skip(player);
                return true;
            case NetIntentKind.MapTeleport:
                return MapTeleportFor(client, player, intent);
            case NetIntentKind.RailSteer:
                _state.World.Railway.Steer(player.Id, CartInput.Unpack(intent.Material), intent.Direction);
                return true;
            case NetIntentKind.ScanStart:
                return BookScanReplay.Start(_state.World, player, intent, _state.Elapsed);
            case NetIntentKind.ScanComplete:
                return BookScanReplay.Complete(_state.World, player, intent, _state.Elapsed);
            case NetIntentKind.ScanCancel:
                return BookScanReplay.Cancel(player);
            case NetIntentKind.OrbTable:
                return _state.World.Interactions.Arcana.OrbTable.Apply((intent.X, intent.Y, intent.Z), context, intent.TableMove);
            case NetIntentKind.TakeStationTool:
                return _state.World.Interactions.Upgrades.TryTake((intent.X, intent.Y, intent.Z), intent.Slot, context);
            case NetIntentKind.WireHang:
                return _state.World.Electricity.Hang(context, (intent.X, intent.Y, intent.Z),
                    (intent.X + intent.NormalX, intent.Y + intent.NormalY, intent.Z + intent.NormalZ), intent.Recipe);
            case NetIntentKind.WireCut:
                return _state.World.Electricity.Cut(context, intent.Slot);
            case NetIntentKind.PickRecipe:
                return SideConfigInteraction.MayConfigure(player.Inventory.HeldItem, _state.World.GetChunkManager(), (intent.X, intent.Y, intent.Z))
                       && Vector3.Distance(intent.Eye, intent.Cell + new Vector3(0.5f)) <= World.InteractionReach + 1f
                       && _state.World.Interactions.SideConfig.ApplyPick((intent.X, intent.Y, intent.Z), intent.Slot);
            default:
                return false;
        }
    }

    // A creative player's right-click on its map: the /tp of a command, over the named column at the height the server has
    // the player at; what refuses it (a sealed chamber) is told as a toast
    private bool MapTeleportFor(ClientConnection client, ServerPlayer player, in WorldIntent intent)
    {
        if (!player.Creative || MathF.Abs(intent.X) > WorldIntentCodec.MaxCoordinate
            || MathF.Abs(intent.Z) > WorldIntentCodec.MaxCoordinate) return false;
        var traveler = new ServerCommandPlayer(client, player, _state);
        if (traveler.TryTeleport(MapTeleport.FeetOver(intent.X, intent.Z, traveler.Feet), out var refusal)) return true;
        player.Toasts.Enqueue(refusal);
        return false;
    }

    // Whether an intent is a hand at work (an attack, a break, a placement, a use, a throw or shot, a cast, a hammer or
    // reap, a rod's cast or reel); letting go of one (a break given up, a use button released, a lowered bow or blade) is not
    private static bool NeedsAHand(in WorldIntent intent) => intent.Kind switch
    {
        NetIntentKind.BreakStart or NetIntentKind.BreakComplete or NetIntentKind.Place or NetIntentKind.PlaceSite or NetIntentKind.Use
            or NetIntentKind.UseCharge or NetIntentKind.Throw or NetIntentKind.Attack or NetIntentKind.Cast
            or NetIntentKind.ChargeStart or NetIntentKind.ChargeRelease or NetIntentKind.Hammer or NetIntentKind.StumpHit or NetIntentKind.Reap or NetIntentKind.FishCast
            or NetIntentKind.FishReel => true,
        NetIntentKind.Shoot => intent.Charge > 0f,
        NetIntentKind.HeavyCharge => intent.Slot is 0 or WorldIntent.LetGoSlot,
        _ => false,
    };

    // Leaving the scene, and letting go of a break, a used thing, a drawn bow, a raised blade or a scan
    private static bool MayActInScene(in WorldIntent intent) => intent.Kind switch
    {
        NetIntentKind.SceneSkip or NetIntentKind.BreakAbort or NetIntentKind.UseRelease or NetIntentKind.ScanCancel => true,
        NetIntentKind.Shoot or NetIntentKind.HeavyCharge => !NeedsAHand(intent),
        _ => false,
    };

    // A change to the sides of a pipe or machine within reach of the player's eye (the panel freezes the look, so its aim is
    // not judged)
    private bool SideConfigFor(ServerPlayer player, in WorldIntent intent)
    {
        var center = intent.Cell + new Vector3(0.5f);
        return SideConfigInteraction.MayConfigure(player.Inventory.HeldItem, _state.World.GetChunkManager(), (intent.X, intent.Y, intent.Z))
               && Vector3.Distance(intent.Eye, center) <= World.InteractionReach + 1f
               && _state.World.Interactions.SideConfig.Apply((intent.X, intent.Y, intent.Z), intent.Slot, intent.SideRole,
                   intent.SideConnected, intent.SidePort);
    }

    // A wind-up the others see only when the hand it names holds an item with a timed use (a bow's draw holds until its
    // Shoot intent lets it go); it changes nothing
    private static bool UseChargeFor(ServerPlayer player, in WorldIntent intent)
    {
        var offhand = intent.Slot != 0;
        if (offhand && !player.Inventory.OffhandUsable) return false;
        Item? item;
        using (player.Inventory.UseHand(offhand))
            item = player.Inventory.HeldItem;
        if (item is not { UseSeconds: > 0f }) return false;
        player.NoteAction(offhand ? NetPlayerAction.UseChargeOffhand : NetPlayerAction.UseCharge);
        return true;
    }

    // A raised heavy blow or whip counts, and is shown to the others, only when the held item has one; lowering it always
    // is. The server times the charge from here, a whip's until its lash is let go
    private bool HeavyChargeFor(ServerPlayer player, in WorldIntent intent)
    {
        var letGo = intent.Slot == WorldIntent.LetGoSlot;
        if (letGo && player.Whip.LetGo(player.Inventory.HeldItem, _state.Elapsed, NetworkConfig.NetAttackSlackSeconds))
        {
            player.NoteAction(NetPlayerAction.WhipLash);
            return true;
        }
        if (intent.Slot != 0)
        {
            player.BladeCharge.Lower();
            player.Whip.Drop();
            player.NoteAction(NetPlayerAction.HeavyChargeLowered);
            return !letGo;
        }
        if (player.Inventory.HeldItem is { Whip: not null } whip)
        {
            player.Whip.Raise(whip, _state.Elapsed);
            player.NoteAction(NetPlayerAction.WhipRaise);
            return true;
        }
        if (player.Inventory.HeldItem is not { Heavy: not null } blade) return false;
        player.BladeCharge.Raise(blade, _state.Elapsed);
        player.NoteAction(NetPlayerAction.HeavyCharge);
        return true;
    }

    // The player's own ray from the intent's eye along its aim lands on the cell the intent names:
    // within reach, with nothing in the way
    private bool AimsAt(ServerPlayer player, in WorldIntent intent, out Vector3 normal) =>
        _state.World.Actions.RaycastFor(player.Context, includeFluids: false, out var hit, out normal) && hit == intent.Cell;

    // Whether the placement is the crouch bridge the player's own ray finds: the very support and face it names
    private bool IsBridgeFor(ServerPlayer player, in WorldIntent intent) =>
        player.Context.IsSneaking
        && CrouchBridge.TryTarget(player.Context.Eye, player.Context.Forward, World.InteractionReach,
            _state.World.GetChunkManager(), out var support, out var face)
        && support == intent.Cell && face == intent.Normal;

    // A loaded cell holding a block that can be mined: not air, not a fluid
    private bool TryMineable(in WorldIntent intent, out ushort id, out byte state) =>
        _state.World.GetChunkManager().TryGetCell(intent.X, intent.Y, intent.Z, out id, out state)
        && id != 0 && !BlockType.IsFluid(id);

    private bool StartBreak(ServerPlayer player, in WorldIntent intent)
    {
        player.Breaking.Reset();
        if (!AimsAt(player, intent, out var normal) || !TryMineable(intent, out var id, out var state))
            return false;
        var inventory = player.Inventory;
        // The break counts on from the damage the block already took, as the client's does
        var chunks = _state.World.GetChunkManager();
        var prior = MinedDamage.Of(chunks, intent.X, intent.Y, intent.Z, id, state);
        // The row of a wide trunk shares the hits, found the way the client found it
        var row = ChopRow.Beside(chunks, intent.X, intent.Y, intent.Z, id, state, ChopRow.FaceOf(normal, intent.Direction));
        player.Breaking.Start(intent.X, intent.Y, intent.Z, id, state, inventory.HeldItem,
            inventory.SelectedBlockId, inventory.SelectedToolInstance, _state.Elapsed,
            inventory.Equipment.Stats.MiningFactor, prior, LeftClickAction.SideFaceOf(normal), inventory.Equipment.HandBlockBonus, row);
        // The first hit lands with the start; the rest as the server's clock reaches them (PlayerSessions.TickPlayers)
        _breaks.Landed(player);
        SoundHit(player, intent, id);
        return true;
    }

    /// <summary>
    /// A break the client ended short of breaking: the player's progress ends (and the swing the others see), and the
    /// block keeps the damage the server's own clock allows of what the client claims, sent to every client.
    /// </summary>
    private bool AbortBreak(ServerPlayer player, in WorldIntent intent)
    {
        if (!player.Breaking.Abort(intent.X, intent.Y, intent.Z, intent.Charge, _state.Elapsed,
                NetworkConfig.NetBreakSlackSeconds, out var kept))
            return false;
        if (TryMineable(intent, out _, out _))
            _breaks.Ended(intent.X, intent.Y, intent.Z, kept, player.Breaking);
        return true;
    }

    private bool CompleteBreak(ServerPlayer player, in WorldIntent intent)
    {
        if (!AimsAt(player, intent, out _) || !TryMineable(intent, out var id, out _))
        {
            player.Breaking.Reset();
            return false;
        }

        var inventory = player.Inventory;
        var verdict = player.Breaking.Complete(intent.X, intent.Y, intent.Z, id, inventory.SelectedBlockId,
            inventory.SelectedToolInstance, player.Creative, _state.Elapsed, NetworkConfig.NetBreakSlackSeconds);
        if (verdict != BreakVerdict.Break) return false;
        // A creative break takes the one block, whatever break was in progress before
        if (!player.Creative) _breaks.TakeRowDown(player, intent.Cell);
        if (!_state.World.Actions.BreakBlockFor(player.Context, intent.Cell)) return false;
        SoundHit(player, intent, id);
        return true;
    }

    // A mining or hammer blow's hit sound at the cell, for the players near it but the one whose own client already
    // played it. The others hear a break's first blow and its last, not every one between.
    private void SoundHit(ServerPlayer player, in WorldIntent intent, ushort id) =>
        _state.World.Sounds.PlayAt(SfxLibrary.HitGroupOf(id), intent.Cell + new Vector3(0.5f), player.Id);

    /// <summary>
    /// One tool hit on the work station the intent names: the station's tool in hand, the player's own ray landing on
    /// the station's cell, and the station's own hit gap run down (the tool's pace, less jitter slack). The station
    /// manager counts the hit and, on the last, drops the recipe's result and byproduct; the station broadcast carries
    /// the rest. On a block a tool works by stages (a knife on a cheese) it is one working instead
    /// (<see cref="Interaction.StageWorkInteraction"/>).
    /// </summary>
    private bool HammerFor(ServerPlayer player, in WorldIntent intent)
    {
        var held = player.Inventory.HeldItem;
        var stageWork = _state.World.Interactions.StageWork;
        if (stageWork.TakesTool(held, intent.Cell))
            return AimsAt(player, intent, out _) && stageWork.TryUse(World.InteractionReach, player.Context);
        if (!HoldsStationTool(held, intent) || !AimsAt(player, intent, out _))
            return false;
        var gap = Mining.HitGapSeconds(held, player.Inventory.Equipment.Stats.MiningFactor);
        if (_state.World.Interactions.WorkStationHit(intent.Cell, gap, BloomeryConfig.HammerSlackSeconds, player.Quests).Kind == WorkHitKind.Refused)
            return false;
        if (TryMineable(intent, out var station, out _))
            SoundHit(player, intent, station);
        return true;
    }

    /// <summary>
    /// A pick from a work station's recipe list: the station's tool in hand, the player's own ray landing on the
    /// station's cell, then the pick itself (<see cref="SmithingStations.Select"/>), which needs the recipe offered for
    /// the stack on the station. The tool's hits work it; the station broadcast carries the outcome.
    /// </summary>
    private bool ForgeFor(ServerPlayer player, in WorldIntent intent)
    {
        if (!HoldsStationTool(player.Inventory.HeldItem, intent) || !AimsAt(player, intent, out _))
            return false;
        return _state.World.Stations.Smithing.Select(intent.Cell, intent.Recipe);
    }

    // Whether the held item is the tool of the work station in the intent's cell
    private bool HoldsStationTool(Item? held, in WorldIntent intent) =>
        _state.World.GetChunkManager().TryGetCell((int)intent.Cell.X, (int)intent.Cell.Y, (int)intent.Cell.Z, out var id, out _)
        && Mining.IsStationTool(held, BlockType.ById[id]?.WorkStation);

    private bool PlaceFor(ServerPlayer player, in WorldIntent intent)
    {
        // A crouched bridge (CrouchBridge) is judged by its own rule along the player's ray instead, since that ray may
        // look past the block underfoot through the empty cell.
        if (!IsBridgeFor(player, intent) && !SeesFace(player, intent)) return false;
        if (!_state.World.Actions.TryPlaceSelectedBlockAt(player.Context, intent.Cell, intent.Normal, out var offhand))
            return false;
        player.NoteAction(offhand ? NetPlayerAction.PunchOffhand : NetPlayerAction.Punch);
        return true;
    }

    // Whether the face an intent places against is the server ray's own, or another face of the same cell turned
    // toward the eye (a third-person aim reports the camera ray's face). Never a face the eye
    // cannot see, which would place through the block.
    private bool SeesFace(ServerPlayer player, in WorldIntent intent) =>
        AimsAt(player, intent, out var normal)
        && (intent.Normal == normal || NetValidation.FaceFacesEye(intent.Cell, intent.Normal, intent.Eye));

    // A big machine's building site, where the client's ghost of it stood; free, like the ghost
    private bool PlaceSiteFor(ServerPlayer player, in WorldIntent intent)
    {
        if (ContentRegistry.SiteRecipeFor(intent.Recipe) is not { } recipe || !SeesFace(player, intent)
            || !_state.World.RightClick.Site.TryPlace(player.Context, intent.Cell, intent.Normal, recipe)) return false;
        player.NoteAction(NetPlayerAction.Punch);
        return true;
    }

    // A scythe's landed sweep reaps round the cell its client names: with a scythe in hand, for a sweep this
    // player really made, round a cell within its edit reach
    private bool ReapFor(ServerPlayer player, in WorldIntent intent)
    {
        if (player.Inventory.HeldItem?.Sweep == null) return false;
        if (!NetValidation.InEditReach(player.Position, intent.X, intent.Y, intent.Z, NetworkConfig.NetMaxEditReachBlocks))
            return false;
        if (!player.TryReap()) return false;
        _state.World.Actions.ReapFor(player.Context, intent.Cell);
        return true;
    }

    private bool AttackFor(ServerPlayer player, in WorldIntent intent)
    {
        // A swing needs the weapon that makes it in hand (a slice a slicing blade, a sword swing a
        // sword, a punch anything else), and lands only at its own pace. A swing that strikes
        // nothing is still a legal swing.
        var held = player.Inventory.HeldItem;
        if (NetAttacks.PatternOf(intent.Attack) != (held?.Attack ?? AttackPattern.Punch))
            return false;
        // A heavy blow needs a blade that has one, and is only as charged as the server's own clock allows
        var charge = 0f;
        if (intent.Attack == NetAttackKind.SwordHeavy)
        {
            if (held?.Heavy == null) return false;
            charge = player.BladeCharge.ShareAt(held, intent.Charge, _state.Elapsed, NetworkConfig.NetAttackSlackSeconds);
        }
        // A whip's lash lands only once it was wound up and let go
        if (intent.Attack == NetAttackKind.WhipLash)
        {
            if (player.Whip.Land(held, intent.Charge, NetworkConfig.NetAttackSlackSeconds) is not { } share) return false;
            charge = share;
        }
        if (!player.TryAttack(intent.Attack, held, _state.Elapsed, NetworkConfig.NetAttackSlackSeconds))
            return false;
        switch (intent.Attack)
        {
            case NetAttackKind.Punch:
                _state.World.LeftClick.PunchFor(player.Context);
                break;
            case NetAttackKind.Slice:
            case NetAttackKind.SliceReturn:
                _state.World.LeftClick.SliceFor(player.Context, intent.Attack == NetAttackKind.SliceReturn);
                break;
            case NetAttackKind.WhipLash:
                _state.World.LeftClick.Whip.StrikeFor(player.Context, player.Context.ViewDirection, charge);
                break;
            default:
                _state.World.LeftClick.SwordFor(player.Context, NetAttacks.SwordSwingOf(intent.Attack), charge);
                break;
        }
        return true;
    }

    /// <summary>
    /// Casts the held staff's slot the intent names through the one cast seam
    /// (<see cref="SpellCaster.CastFor"/>): a staff in hand, the slot its selected one and bound to a
    /// valid recipe, the player's own cast pace, then the mana billed last (free in creative). The
    /// pool is sent at once on a spend or a refusal for mana. <paramref name="charge"/> is how much of a full charge
    /// the server's own clock made of the hold, 0 for a plain cast; <paramref name="onSelf"/> casts it on the player.
    /// </summary>
    private bool CastFor(ServerPlayer player, in WorldIntent intent, float charge, bool onSelf = false)
    {
        var verdict = _state.World.Caster.CastFor(player.Context, intent.Slot, player.Casting, _state.Elapsed,
            NetworkConfig.NetCastSlackSeconds, charge, onSelf);
        // TickStatus only sees a mana change across its own tick, so a spend between ticks, or a cast
        // refused on mana the client predicted from a stale mirror, must send the pool now
        if (verdict is CastVerdict.Cast or CastVerdict.NoMana)
            player.StatusDirty = true;
        if (verdict != CastVerdict.Cast)
            return false;
        // Other clients see the gesture once per cast, not on every delivery of a held channel; a self cast turns the
        // staff toward the body instead
        if (onSelf) player.NoteAction(NetPlayerAction.SelfCast);
        else if (!player.Casting.Continued) player.NoteAction(NetPlayerAction.Cast);
        return true;
    }

    /// <summary>
    /// Begins the player's charge of the slot the intent names when the staff in its hand holds a circle there that
    /// can be charged (<see cref="CircleCastRules.Prepare"/>): the hold's clock is the server's from here on.
    /// </summary>
    private bool ChargeFor(ServerPlayer player, in WorldIntent intent)
    {
        if (CircleCastRules.Prepare(player.Inventory, intent.Slot, out _, out var reading) != CastVerdict.Cast
            || !reading!.Chargeable)
            return false;
        player.Context.Charge.Begin(ChargeLook.Of(reading), player.Inventory.SelectedToolInstance, intent.Slot,
            _state.Elapsed, player.Status.Health, intent.OnSelf);
        return true;
    }

    /// <summary>
    /// Starts the player's dodge clock for the dodge its body just began: no blow lands on it until the clock runs
    /// out. Refused while the last dodge has not rested (the clock's own cooldown), so a client cannot chain them into
    /// a standing invulnerability; the stamina is the client's to pay. Other clients see the slide.
    /// </summary>
    private static bool DodgeFor(ServerPlayer player, in WorldIntent intent)
    {
        if (player.Flying || !player.Dodge.TryStart(intent.Dodge, stamina: null, free: true))
            return false;
        player.NoteAction(intent.Dodge switch
        {
            DodgeDirection.Left => NetPlayerAction.DodgeLeft,
            DodgeDirection.Right => NetPlayerAction.DodgeRight,
            DodgeDirection.BackLeft => NetPlayerAction.DodgeBackLeft,
            DodgeDirection.BackRight => NetPlayerAction.DodgeBackRight,
            _ => NetPlayerAction.DodgeBack,
        });
        return true;
    }

    /// <summary>
    /// Brings a dead <paramref name="player"/> back (full health, at its respawn eye or else the
    /// join spawn), snaps its client there with a <see cref="NetMessage.PlayerCorrection"/> whose
    /// ack its states must carry before they move it again, and tells it its fresh status.
    /// </summary>
    private bool RespawnFor(ClientConnection client, ServerPlayer player)
    {
        player.Respawn(_state.JoinSpawn ?? _state.World.Camera.Position);
        PlayerSessions.SendPlayerCorrection(client, player.IssueCorrection(), player.Position);
        PlayerSessions.SendPlayerStatus(client, player);
        Log.WriteLine($"net: {client.Name} (#{client.Id}) respawned");
        return true;
    }

    private static void SendIntentResult(ClientConnection client, int seq, bool accepted)
    {
        // The client predicted the intent, on its stations too
        client.Stations.Expect();
        using var writer = new PacketWriter(NetMessage.IntentResult);
        writer.Write(seq);
        writer.Write(accepted);
        client.Send(writer.ToArray());
    }

    // Whether what the client predicted round the target may have been a big wheel, whose cells reach further from it than
    // any other block's: one refused in its hand, or one still standing there
    private bool ReachesAWheel(ServerPlayer player, in WorldIntent intent) =>
        BlockType.ById[player.Inventory.SelectedBlockId] is { WheelRimId: not 0 }
        || WheelShape.IsWheelCell(_state.World.GetChunkManager().GetBlockGlobal(intent.X, intent.Y, intent.Z));

    /// <summary>
    /// Sends the authoritative state of every loaded cell within <paramref name="radius"/> (on each
    /// axis) of (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), tagged with the
    /// intent <paramref name="seq"/> it answers: whatever the client predicted around that target
    /// (the cell itself, the face neighbor it placed into, a popped pebble above, a structure's
    /// cells) snaps to what the server has, accepted or not.
    /// </summary>
    private void SendCellCorrection(ClientConnection client, int seq, int x, int y, int z, int radius)
    {
        var manager = _state.World.GetChunkManager();
        _correctionScratch.Clear();
        for (var dx = -radius; dx <= radius; dx++)
        for (var dy = -radius; dy <= radius; dy++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            if (manager.TryGetCell(x + dx, y + dy, z + dz, out var id, out var state))
                _correctionScratch.Add(new NetCellChange(x + dx, y + dy, z + dz, id,
                    WireCellState.Resolve(x + dx, y + dy, z + dz, id, state),
                    manager.IsPlacedSiteLocked(id, x + dx, y + dy, z + dz)));
        }

        using var writer = new PacketWriter(NetMessage.BlockCorrection);
        writer.Write(seq);
        writer.Write(_correctionScratch.Count);
        foreach (var cell in _correctionScratch)
            NetCellChangeCodec.Write(writer, cell);
        client.Send(writer.ToArray());
    }
}
