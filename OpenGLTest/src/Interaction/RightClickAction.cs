using System;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Player.Guard;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The right-click action: the chain that hands a right-click to the first thing that claims it (a
/// station or an openable block, then a spell table, then a held staff's cast, then the held item's own use, otherwise
/// a placement), for the
/// local player or a server's player, plus the local player's timed use charge. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class RightClickAction
{
    private readonly World _world;
    private readonly bool _clientMode;

    private bool IsPlaying => _world.IsPlaying;
    private Camera Camera => _world.Camera;
    private PlayerModel Player => _world.Player;
    private Inventory Inventory => _world.Inventory;
    private LocalPlayer LocalPlayer => _world.LocalPlayer;
    private LeftClickAction LeftClick => _world.LeftClick;
    private BlockPlacer Placer => _world.Placer;
    private ThrowAction Throws => _world.Throws;
    private BlockInteractions Interactions => _world.Interactions;
    private WorldItemUse ItemUse => _world.ItemUse;
    private SpellCaster Caster => _world.Caster;

    internal RightClickAction(World world, bool clientMode)
    {
        _world = world;
        _clientMode = clientMode;
        Lantern = new Simulation.Lanterns.LanternInteraction(world, clientMode);
        Stump = new Simulation.Stumps.StumpInteraction(world, clientMode);
        Site = new Simulation.Building.SiteInteraction(world, clientMode);
        Statue = new Simulation.Garden.StatueInteraction(world, clientMode);
        Pedestal = new Simulation.Museum.PedestalInteraction(world, clientMode);
        Tap = new Simulation.Tapping.TapInteraction(world, clientMode);
        Milk = new Simulation.Milking.MilkInteraction(world, clientMode);
        Taming = new Entities.Taming.TamingInteraction(world, clientMode);
        Dummy = new DummyInteraction(world, clientMode);
        Shear = new ShearInteraction(world, clientMode);
        Charge = new ChargeCasting(world, clientMode);
    }

    /// <summary>The local player's charge of a spell that is not held.</summary>
    internal ChargeCasting Charge { get; }

    internal Simulation.Lanterns.LanternInteraction Lantern { get; }

    internal Simulation.Stumps.StumpInteraction Stump { get; }

    /// <summary>Setting down a building site and bringing parts to it.</summary>
    internal Simulation.Building.SiteInteraction Site { get; }

    /// <summary>The right-click on a Lost Garden statue: a gift laid into its hands or taken back.</summary>
    internal Simulation.Garden.StatueInteraction Statue { get; }

    /// <summary>Setting fossils on a museum pedestal and taking them out.</summary>
    internal Simulation.Museum.PedestalInteraction Pedestal { get; }

    /// <summary>The right-click of a sap extractor on a tap hole.</summary>
    internal Simulation.Tapping.TapInteraction Tap { get; }

    /// <summary>The right-click of a bucket on an animal that gives milk.</summary>
    internal Simulation.Milking.MilkInteraction Milk { get; }

    /// <summary>The sneaking right-click that takes a training dummy back.</summary>
    internal DummyInteraction Dummy { get; }

    /// <summary>The right-click of a knife on a woolly cloud sheep.</summary>
    internal ShearInteraction Shear { get; }

    /// <summary>The right-click on an animal: feeding, saddling, stay and follow, mounting.</summary>
    internal Entities.Taming.TamingInteraction Taming { get; }

    private float _useChargeSeconds;
    private ushort _useItemId;

    // The hand a timed use is charging in, so its completion runs on that hand and not on whichever hand the next
    // click would pick; _forcedHand pins TryUseSelected to one hand for exactly that run
    private bool _useOffhand;
    private bool? _forcedHand;

    // Whether the newest click went to a Lost Garden's puzzle
    private bool _puzzleTouched;

    // The slot the last local cast went out on, and whether on the caster, which a client's Cast intent names
    private int _castSlot;
    private bool _castOnSelf;

    /// <summary>
    /// Right-click: runs the first thing that claims the click - a campfire, quern, kiln or cast
    /// mold interaction or an openable block, then a spell table (claimed with no side effect unless
    /// a block is in hand), then a held staff's cast of its selected spell slot (through
    /// <see cref="SpellCaster"/>; a staff never places, and a client raises a
    /// <see cref="NetIntentKind.Cast"/> intent for its server to bill and run), then the selected
    /// slot's own <see cref="Item.OnUse"/> (a bucket scoops
    /// or pours, flint grounds a pile, a firestarter strikes), otherwise places the selected
    /// block. A successful tool use morphs the instance in place, so every hotbar slot holding
    /// that bucket flips with it and scooping and pouring alternate on one button. Returns
    /// whether the click was claimed, so a plain throwable only starts charging when nothing
    /// here owned it - a mudball aimed at a lit campfire cooks instead of being thrown. A block in hand
    /// never places against a block with a right-click activation (<see cref="BlockActivation"/>): that
    /// block's interaction runs as it would for an empty hand, and a click it refuses is spent. A crouched
    /// click with a block in hand skips every block interaction and places it.
    /// False unless the world is playing: nothing may edit an unloaded world.
    /// </summary>
    internal bool TryUseSelected(float maxDistance) => TryUseSelected(maxDistance, out _);

    /// <summary>
    /// <see cref="TryUseSelected(float)"/> that also hands back what claimed the click, so the
    /// caller can open the spell builder on a <see cref="RightClickOutcome.SpellTable"/> claim (a
    /// client raises a plain Use intent for it, like any other non-placement claim).
    /// </summary>
    internal bool TryUseSelected(float maxDistance, out RightClickOutcome outcome) =>
        UseLocal(maxDistance, beginTimedUse: false, out outcome);

    /// <summary>
    /// The input's right-click: <see cref="TryUseSelected(float, out RightClickOutcome)"/>, except that a held item with
    /// a timed use (<see cref="Item.UseSeconds"/>) starts charging once no block, station or staff has claimed the click
    /// (<see cref="RightClickOutcome.UseCharge"/>), so a chest, door or altar under the crosshair always wins over a bandage.
    /// </summary>
    internal bool TryUseOrBeginCharge(float maxDistance, out RightClickOutcome outcome) =>
        UseLocal(maxDistance, beginTimedUse: true, out outcome);

    private bool UseLocal(float maxDistance, bool beginTimedUse, out RightClickOutcome outcome)
    {
        var local = LocalPlayer.LocalContext();
        // A shard loaded as fuel by a plain click ends the hold: its repeat would light the kiln with the next one
        var igniter = local.Inventory.HeldItem is IgniteItem { SpendsItself: true } && !local.IsSneaking;
        // Read before the use, which may leave another item in the hand (a read scroll its paper)
        var endsHold = local.Inventory.HeldItem is { UseEndsHold: true };
        var handWasFull = local.Inventory.HeldItem != null;
        Interactions.VesselMoved = false;
        Statue.Claimed = false;
        Interactions.TakeOut.AtStation = false;
        _puzzleTouched = false;
        var claimed = TryUseSelected(maxDistance, local, out outcome, beginTimedUse: beginTimedUse);
        // A crucible or bucket is set down or lifted once a press: a held button would pick it straight back up
        if (Interactions.VesselMoved) IsHoldSpent = true;
        // A flower is touched, a dial turned and a stone pulled once a press
        if (_puzzleTouched) IsHoldSpent = true;
        // Nor does a station that took the last thing in hand (a pickaxe into the crucible) hand it back to the bare hand
        if (outcome == RightClickOutcome.Station && handWasFull && local.Inventory.HeldItem == null) IsHoldSpent = true;
        if (igniter && outcome == RightClickOutcome.Station) IsHoldSpent = true;
        if (outcome == RightClickOutcome.ItemUse && endsHold) IsHoldSpent = true;
        // Track is laid a click at a time: a held button repeating it would end the span where it starts
        if (outcome is RightClickOutcome.Rail or RightClickOutcome.Wire) IsHoldSpent = true;
        // The press that brings the last part in must not go on to work the machine it made
        if (outcome == RightClickOutcome.Site) IsHoldSpent = true;
        // A cast on yourself is one cast a press, even of a held heart: a held button does not stream it
        if (outcome is RightClickOutcome.Cast or RightClickOutcome.CastCharge && _castOnSelf) IsHoldSpent = true;
        // A saddle or chests on or off, or a seat taken, happens once a press: a held button repeating it would put the saddle
        // that just came off straight back on
        if (outcome == RightClickOutcome.Station && Taming.LastUse is MobUseKind.Saddle or MobUseKind.Unsaddle
                or MobUseKind.RefuseRidden or MobUseKind.Mount or MobUseKind.Pack or MobUseKind.Unpack or MobUseKind.RefusePacked
                or MobUseKind.OpenChests or MobUseKind.RefuseFierce)
            IsHoldSpent = true;
        if (outcome == RightClickOutcome.Station && (Dummy.Taken || Shear.Claimed)) IsHoldSpent = true;
        // A crouched click works a station once a press: a repeat would take out what the press put in, or go on to spin a
        // wheel it just emptied
        if (outcome == RightClickOutcome.Station && Interactions.TakeOut.AtStation) IsHoldSpent = true;
        // Nor does a statue give straight back what it was just given
        if (Statue.Claimed) IsHoldSpent = true;
        if (outcome == RightClickOutcome.Pour)
            PourHoldCell = Interactions.LastPourCell;
        if (outcome == RightClickOutcome.Tap)
            TapHole = Tap.LastHole;
        if (outcome == RightClickOutcome.Milk)
        {
            MilkedAnimal = Milk.LastAnimal;
            MilkedIntoOffhand = LastUseOffhand;
        }
        // A refused tap or milking warns once a press: a held button repeating it would only repeat the warning
        if (outcome is RightClickOutcome.TapRefused or RightClickOutcome.MilkRefused) IsHoldSpent = true;
        // A charge that just began is no use yet: its completion runs the click again, and that one raises the intent
        if (outcome is RightClickOutcome.UseCharge or RightClickOutcome.CastCharge) return true;
        // A connected client predicted the click; the server replays it for this player. A
        // placement names the face it went against (the server checks the player can see it), any
        // other claim only the cell under the crosshair, which scopes the correction sent back.
        if (!claimed || !_clientMode) return claimed;

        if (outcome == RightClickOutcome.Place)
            _world.Intents.RaiseIntent(WorldIntent.Place(Camera.AimEye, Camera.LastAimDirection, Placer.LastPlaceHit, Placer.LastPlaceNormal));
        else if (outcome == RightClickOutcome.Wire)
        {
            if (_world.Electricity.Clicks.TakeIntent() is { } wire) _world.Intents.RaiseIntent(wire);
        }
        else if (outcome == RightClickOutcome.Cast)
            _world.Intents.RaiseIntent(WorldIntent.Cast(Camera.AimEye, Camera.LastAimDirection, _castSlot, _castOnSelf));
        else
        {
            _world.Intents.RaiseIntent(WorldIntent.Use(Camera.AimEye, Camera.LastAimDirection,
                LeftClick.HasSelectedBlock ? LeftClick.SelectedBlockPosition : null));
            // The server holds the button from this Use on, so letting go has to reach it too
            _useIntentThisHold = true;
        }

        return claimed;
    }

    // Whether this hold of the button raised a Use intent, which its let-go answers with a UseRelease
    private bool _useIntentThisHold;

    /// <summary>The mold the local player's held right-click is pouring into: set by the press whose chain bound the
    /// pour (<see cref="RightClickOutcome.Pour"/>) and cleared when the button is let go. While it is set the input holds
    /// the click instead of repeating it.</summary>
    internal System.Numerics.Vector3? PourHoldCell { get; private set; }

    /// <summary>The tap hole (cell and side) the local player's held right-click is draining: set by the press that
    /// started the tap (<see cref="RightClickOutcome.Tap"/>) and cleared when the button is let go. While it is set the
    /// input holds the click instead of repeating it.</summary>
    internal (int X, int Y, int Z, int Face)? TapHole { get; private set; }

    /// <summary>The animal the local player's held right-click is milking: set by the press that started it
    /// (<see cref="RightClickOutcome.Milk"/>) and cleared when the button is let go. While it is set the input holds the
    /// click instead of repeating it.</summary>
    internal Entities.Wildlife.Animal? MilkedAnimal { get; private set; }

    /// <summary>Whether the container that milk runs into is in the offhand.</summary>
    internal bool MilkedIntoOffhand { get; private set; }

    /// <summary>
    /// Whether the right button, still down, has done all it may until it is let go: a finished timed use emptied the hand
    /// (the last shard lit a kiln, and a repeat with the bare hand would lift the crucible back out of it), or a shard went
    /// into a cold hearth. While it is set the input holds the click instead of repeating it.
    /// </summary>
    internal bool IsHoldSpent { get; private set; }

    /// <summary>Tells the local player, once a hold, why a cast it asked for did not start.</summary>
    internal CastRefusalNotice Refusals { get; } = new();

    /// <summary>
    /// The input's report of the use (right) button each frame: the local player's
    /// <see cref="PlayerContext.UseHeld"/>, which a crucible pours on. Letting it go ends the pour hold and, on a
    /// connected client whose hold raised a Use, tells the server with a <see cref="NetIntentKind.UseRelease"/>.
    /// </summary>
    internal void SetUseHeld(bool held)
    {
        var local = LocalPlayer.LocalContext();
        if (!held) IsHoldSpent = false;
        if (!held) Charge.ButtonUp();
        if (!held) Refusals.ButtonUp();
        if (local.UseHeld && !held)
        {
            PourHoldCell = null;
            TapHole = null;
            MilkedAnimal = null;
            // Letting go ends a held channel, here at once and on the server by the same release
            var channeled = local.Channel.IsHeld;
            local.Channel.Stop();
            if (_clientMode && (_useIntentThisHold || channeled))
                _world.Intents.RaiseIntent(WorldIntent.UseRelease(Camera.AimEye, Camera.LastAimDirection));
            _useIntentThisHold = false;
        }
        local.UseHeld = held;
    }

    /// <summary>
    /// <see cref="TryUseSelected(float)"/> for <paramref name="player"/>: every station
    /// interaction, the staff's cast (local players only: a server takes casts as their own intent),
    /// the item's own use (its tool morph, durability and cooldown) and the placement
    /// cost run against that player's inventory, aim and creative flag. Single player passes its
    /// own camera's context; a server passes the acting player's. <paramref name="outcome"/> says
    /// what claimed the click; <paramref name="allowPlace"/> false stops the chain before the
    /// placement fallback (a server replaying a click the client said was not a placement).
    /// </summary>
    internal bool TryUseSelected(float maxDistance, PlayerContext player, out RightClickOutcome outcome,
        bool allowPlace = true, bool beginTimedUse = false)
    {
        // The main hand gets the click first; whatever it cannot use falls through to the offhand. Singleplayer, a
        // client's prediction and the server's replay all run this same chain, so they agree on the hand.
        if (_forcedHand is { } forced)
        {
            if (forced && !player.Inventory.OffhandUsable)
            {
                outcome = default;
                return false;
            }
            LastUseOffhand = forced;
            using (player.Inventory.UseHand(forced))
                return TryUseHand(maxDistance, player, out outcome, allowPlace, beginTimedUse);
        }
        LastUseOffhand = false;
        if (TryUseHand(maxDistance, player, out outcome, allowPlace, beginTimedUse))
            return true;
        // A main-hand item with a right-click action of its own owns the button, even when it found nothing to act on
        // (a finished firestarter or bandage): the offhand never takes its click
        if (player.Inventory.HeldItem is { HasRightClickAction: true }) return false;
        // What the main hand left unclaimed raises a guard when anything in hand guards: a shield beats the rest of the
        // offhand, and a sword gives way only to a throwable in the offhand (which throws on the same button)
        if (GuardRules.SourceOf(player.Inventory, out var shieldInOffhand) != null
            && (shieldInOffhand || !ThrowAction.OffhandThrows(player.Inventory)))
        {
            outcome = RightClickOutcome.Guard;
            return false;
        }
        if (player.Inventory.Offhand.IsEmpty || !player.Inventory.OffhandUsable) return false;
        LastUseOffhand = true;
        using (player.Inventory.UseHand(offhand: true))
            return TryUseHand(maxDistance, player, out outcome, allowPlace, beginTimedUse);
    }

    /// <summary>Whether the newest <see cref="TryUseSelected(float, PlayerContext, out RightClickOutcome, bool, bool)"/>
    /// ran in the offhand (it claimed the click, or no hand did and the offhand was the last tried).</summary>
    internal bool LastUseOffhand { get; private set; }

    private bool TryUseHand(float maxDistance, PlayerContext player, out RightClickOutcome outcome,
        bool allowPlace, bool beginTimedUse)
    {
        outcome = RightClickOutcome.None;
        if (!IsPlaying) return false;
        var local = player.Camera != null;
        switch (local)
        {
            case true when Throws.IsThrowCharging:
                return false;
            case true:
                Camera.NotifyPlayerAction();
                break;
        }

        // A bucket held to an udder, before the animal takes the click as a word to stay
        switch (Milk.TryUse(player, maxDistance))
        {
            case Simulation.Milking.MilkClick.Started:
                outcome = RightClickOutcome.Milk;
                return true;
            case Simulation.Milking.MilkClick.Refused:
                outcome = RightClickOutcome.MilkRefused;
                return true;
        }

        // A dummy taken back, a sheep shorn, or an animal under the crosshair takes the click first: its food, a saddle,
        // a word to stay, a ride
        if (Dummy.TryTake(player, maxDistance) || Shear.TryShear(player, maxDistance) || Taming.TryUse(player, maxDistance))
        {
            outcome = RightClickOutcome.Station;
            return true;
        }

        if (Lantern.TryUse(player, maxDistance, out outcome)) return true;

        // The railway before the blocks: a track or cart item in hand, a cart or a switch under the crosshair
        if (_world.Railway.Clicks.TryUse(player, maxDistance))
        {
            outcome = RightClickOutcome.Rail;
            return true;
        }

        // A wire or a wirecutter in hand, on a connector or a wire
        if (_world.Electricity.Clicks.TryUse(player, maxDistance))
        {
            outcome = RightClickOutcome.Wire;
            return true;
        }

        // A piece of a Lost Garden's puzzle or a jungle shrine's bowl, before the crouched placement: a sneaking click turns
        // a dial, or passes a stone, the other way
        if (_world.Landmarks.Puzzles.TryUse(player, maxDistance) || _world.Landmarks.Shrines.TryUse(player, maxDistance, _world.GetChunkManager()))
        {
            LocalPlayer.PunchSwing();
            _puzzleTouched = true;
            outcome = RightClickOutcome.Station;
            return true;
        }

        // A bone goes on a museum pedestal, and a crouched click takes them all off whatever is in hand, once a press
        if (Pedestal.TryUse(player, maxDistance))
        {
            LocalPlayer.PunchSwing();
            _puzzleTouched = true;
            outcome = RightClickOutcome.Station;
            return true;
        }

        // An upgrade kit on a chest, before the chest opens: once a press, or the next kit of the stack would follow it
        if (Interactions.ChestUpgrades.TryUse(maxDistance, player))
        {
            LocalPlayer.PunchSwing();
            _puzzleTouched = true;
            outcome = RightClickOutcome.Station;
            return true;
        }

        // Logs go into a coke oven by the armful, before the crouched placement would set one down against it
        if (Interactions.CokeOvens.TryFillWithBlocks(maxDistance, player))
        {
            LocalPlayer.PunchSwing();
            outcome = RightClickOutcome.Station;
            return true;
        }

        // A crouched click with a block in hand places it against whatever is aimed at and never works the block there,
        // so a chest goes on top of a machine, a chest or a door
        if (player.IsSneaking && player.Inventory.HeldItem is BlockItem)
            return TryPlace(maxDistance, player, allowPlace, out outcome);

        // A building site takes the parts it still needs
        if (Site.TryUse(player, maxDistance))
        {
            LocalPlayer.PunchSwing();
            outcome = RightClickOutcome.Site;
            return true;
        }

        // A garden statue takes one of the held item or gives back what it holds
        if (Statue.TryUse(player, maxDistance))
        {
            LocalPlayer.PunchSwing();
            outcome = RightClickOutcome.Station;
            return true;
        }

        // A stump takes a held log or gives its log back
        if (Stump.TryUse(player, maxDistance))
        {
            LocalPlayer.PunchSwing();
            outcome = RightClickOutcome.Station;
            return true;
        }

        // A sap extractor on a tree: a tap hole starts draining, anything else is refused with a warning
        switch (Tap.TryUse(player, maxDistance))
        {
            case Simulation.Tapping.TapClick.Started:
                outcome = RightClickOutcome.Tap;
                return true;
            case Simulation.Tapping.TapClick.Refused:
                outcome = RightClickOutcome.TapRefused;
                return true;
        }

        // A wrench on a pipe or a machine opens its side configuration before the machine takes the click
        if (Interactions.SideConfig.TryOpen(maxDistance, player, out var sideCell))
        {
            LastSideConfigCell = sideCell;
            outcome = RightClickOutcome.SideConfig;
            return true;
        }

        // An orb table opens its screen, except for an orb in hand that goes on it
        if (Interactions.Arcana.OrbTable.TryOpen(maxDistance, player, out var tableCell))
        {
            LastOrbTableCell = tableCell;
            outcome = RightClickOutcome.OrbTable;
            return true;
        }

        Interactions.LastPourCell = null;
        if (Interactions.Arcana.TryVent(player) || Interactions.TakeOut.TryUse(maxDistance, player)
                                                  || Interactions.Arcana.TryUse(maxDistance, player)
                                                  || Interactions.TryCookOrCollect(maxDistance, player) || Interactions.TryTurnCrank(maxDistance, player)
                                                  || Interactions.TryToggleClutch(maxDistance, player)
                                                  || Interactions.Bells.TryRing(maxDistance, player)
                                                  || Interactions.TryMachineInteract(maxDistance, player)
                                                  || Interactions.TryQuernInteract(maxDistance, player)
                                                  || Interactions.TryTakeStandingCrucible(maxDistance, player) || Interactions.TryTakeIngot(maxDistance, player)
                                                  || Interactions.TryKilnInteract(maxDistance, player) || Interactions.TryBloomeryInteract(maxDistance, player)
                                                  || Interactions.CokeOvens.TryUse(maxDistance, player)
                                                  || Interactions.Upgrades.TryUse(maxDistance, player)
                                                  || Interactions.TryWorkStationInteract(maxDistance, player) || Interactions.Barrels.TryUse(maxDistance, player)
                                                  || Interactions.TryRackInteract(maxDistance, player)
                                                  || Interactions.TryCastInteract(maxDistance, player)
                                                  || Interactions.Smeltery.TryFaucet(maxDistance, player)
                                                  || Interactions.Quench.TryQuench(maxDistance, player)
                                                  || Interactions.TryStandVessel(maxDistance, player)
                                                  || Interactions.Fittings.TryBuild(maxDistance, player)
                                                  || Interactions.Harvest.TryHarvest(maxDistance, player)
                                                  || Interactions.StageWork.TryUse(maxDistance, player)
                                                  || Interactions.TryToggleOpenable(maxDistance, player))
        {
            // A pour is the crucible's own lowering, never a punch
            if (Interactions.LastPourCell != null)
            {
                outcome = RightClickOutcome.Pour;
                return true;
            }
            LocalPlayer.PunchSwing();
            outcome = RightClickOutcome.Station;
            return true;
        }
        // A chest claims the click like the spell table does: opening it is not a strike and changes nothing here
        if (Interactions.TryOpenChest(maxDistance, player, out var chestCell))
        {
            // A magnifying glass searches from a chest as from anywhere else, and opens only one its search found
            if (ChestFilter.IsGlass(player.Inventory.HeldItem) && !(local && _world.Openables.ChestFilter.IsMatch(chestCell.BlockCell())))
            {
                outcome = RightClickOutcome.ChestFilter;
                return true;
            }
            LastContainerCell = chestCell;
            outcome = RightClickOutcome.Container;
            return true;
        }
        // So does a workbench, whose recipes are the local player's own business
        if (Interactions.TryOpenWorkbench(maxDistance, player))
        {
            outcome = RightClickOutcome.Workbench;
            return true;
        }
        // ...and, for a crouched click that did nothing else, so does the window of the tools on it
        if (Interactions.Upgrades.TryOpen(maxDistance, player, out var stationCell))
        {
            LastStationToolsCell = stationCell;
            outcome = RightClickOutcome.StationTools;
            return true;
        }
        // An empty hand on a sign writes on it, the local player's own business too
        if (SignInteraction.TryOpen(_world.GetChunkManager(), maxDistance, player, out var signCell))
        {
            LastSignCell = signCell;
            outcome = RightClickOutcome.Sign;
            return true;
        }
        // A spell table claims the click before the staff casts; opening the builder is not a strike
        if (Interactions.TryOpenSpellTable(maxDistance, player))
        {
            outcome = RightClickOutcome.SpellTable;
            return true;
        }
        // A waystone claims it the same way: discovering it and opening its screen is the local player's own business
        if (Interactions.TryOpenWaystone(maxDistance, player, out var waystoneCell))
        {
            // Paper in hand is bound to a waystone the player knows instead
            if (ItemUse.Scrolls.TryBind(player, waystoneCell))
            {
                LocalPlayer.PunchSwing();
                outcome = RightClickOutcome.ItemUse;
                return true;
            }
            LastWaystoneCell = waystoneCell;
            outcome = RightClickOutcome.Waystone;
            return true;
        }
        // A station's tool on a work station holding a stack claims it the same way: the local player opens the recipe list
        if (Interactions.TryOpenWorkList(maxDistance, player, out var forgeCell))
        {
            LastForgeCell = forgeCell;
            outcome = RightClickOutcome.Forge;
            return true;
        }
        // An empty hand on a smeltery claims it the same way: the local player opens its metal list
        if (Interactions.Smeltery.TryOpenMetalList(maxDistance, player, out var metalCell))
        {
            LastMetalListCell = metalCell;
            outcome = RightClickOutcome.MetalList;
            return true;
        }
        // A tower altar claims it too: the authoritative world begins the ritual (singleplayer, or a server replaying a
        // client's Use intent through this same chain), a client only judges it from its mirror
        if (Interactions.TryUseAltar(maxDistance, player, out var altarCell))
        {
            LastAltarCell = altarCell;
            LastAltarVerdict = _world.Landmarks.UseAltar(altarCell);
            outcome = RightClickOutcome.Altar;
            return true;
        }
        // A garden's gate claims it the same way: the authoritative world turns a key in it, a client only predicts the answer
        if (Interactions.TryUseGardenGate(maxDistance, player, out var gateAnswer))
        {
            LastGateAnswer = gateAnswer;
            outcome = RightClickOutcome.GardenGate;
            return true;
        }
        var item = player.Inventory.HeldItem;
        if (ChestFilter.IsGlass(item))
        {
            outcome = RightClickOutcome.ChestFilter;
            return true;
        }
        if (item is StaffItem)
        {
            // A staff never places; a server's Use replay (no camera) claims nothing, since casts come as Cast intents
            if (!local) return false;
            var slot = HeldStaff.SelectedSlot(player.Inventory);
            // Sneaking casts a circle on its caster: every block use above has had its turn, so this is what a
            // sneaking click with a staff does when nothing usable is aimed at (an old spell keeps its own shapes)
            var onSelf = player.IsSneaking && CircleCastRules.HoldsCircle(player.Inventory, slot);
            _castOnSelf = onSelf;
            // The input's press on a spell that can be charged begins the charge; letting go casts it (ChargeCasting)
            if (beginTimedUse && Charge.TryBegin(player, slot, onSelf))
            {
                outcome = RightClickOutcome.CastCharge;
                return true;
            }
            var verdict = Caster.CastFor(player, slot, Caster.LocalPacing, _world.Clock.Now, 0, onSelf: onSelf);
            if (verdict != CastVerdict.Cast)
            {
                Refusals.Refused(verdict, _world.Hud.Toast);
                return false;
            }
            _castSlot = slot;
            // A held channel gestures once, when it starts
            if (onSelf || !Caster.LocalPacing.Continued) LocalPlayer.CastSwing(onSelf);
            outcome = RightClickOutcome.Cast;
            return true;
        }
        // A timed use charges only once nothing above claimed the click
        if (beginTimedUse && TryBeginUseCharge(player))
        {
            outcome = RightClickOutcome.UseCharge;
            return true;
        }
        // A held block never places against a block that does something on a right-click: that block's interaction
        // above took the click or refused it, and a refused click is spent (only a crouched click places against it)
        if (item is BlockItem && Interactions.AimsAtActivatable(maxDistance, player))
        {
            outcome = RightClickOutcome.Spent;
            return true;
        }
        if (item == null || item is BlockItem || item.UseAction == ItemUseAction.None)
            return TryPlace(maxDistance, player, allowPlace, out outcome);
        if (!ItemUse.DispatchUse(item, maxDistance, player)) return false;
        outcome = RightClickOutcome.ItemUse;
        return true;
    }

    // The chain's placement fallback: the selected block against the aimed face
    private bool TryPlace(float maxDistance, PlayerContext player, bool allowPlace, out RightClickOutcome outcome)
    {
        outcome = RightClickOutcome.None;
        if (!allowPlace || !Placer.TryPlaceSelectedBlock(maxDistance, player)) return false;
        outcome = RightClickOutcome.Place;
        return true;
    }

    /// <summary>The cell of the chest the newest <see cref="RightClickOutcome.Container"/> claim opened.</summary>
    internal System.Numerics.Vector3 LastContainerCell { get; private set; }

    /// <summary>The cell of the waystone the newest <see cref="RightClickOutcome.Waystone"/> claim named.</summary>
    internal System.Numerics.Vector3 LastWaystoneCell { get; private set; }

    /// <summary>The cell of the orb table the newest <see cref="RightClickOutcome.OrbTable"/> claim named.</summary>
    internal System.Numerics.Vector3 LastOrbTableCell { get; private set; }

    /// <summary>The cell of the pipe or machine the newest <see cref="RightClickOutcome.SideConfig"/> claim named.</summary>
    internal System.Numerics.Vector3 LastSideConfigCell { get; private set; }

    /// <summary>The cell of the work station the newest <see cref="RightClickOutcome.Forge"/> claim named.</summary>
    internal System.Numerics.Vector3 LastForgeCell { get; private set; }

    /// <summary>The smeltery cell the newest <see cref="RightClickOutcome.MetalList"/> claim named.</summary>
    internal System.Numerics.Vector3 LastMetalListCell { get; private set; }

    /// <summary>The cell of the crafting station's half the newest <see cref="RightClickOutcome.StationTools"/> claim
    /// named.</summary>
    internal (int X, int Y, int Z) LastStationToolsCell { get; private set; }

    /// <summary>The cell of the sign the newest <see cref="RightClickOutcome.Sign"/> claim named.</summary>
    internal (int X, int Y, int Z) LastSignCell { get; private set; }

    /// <summary>The cell of the altar the newest <see cref="RightClickOutcome.Altar"/> claim named.</summary>
    internal System.Numerics.Vector3 LastAltarCell { get; private set; }

    /// <summary>What the newest <see cref="RightClickOutcome.Altar"/> claim came to: the ritual's start on the
    /// authoritative side, a prediction from the mirror on a client.</summary>
    internal AltarVerdict LastAltarVerdict { get; private set; }

    /// <summary>What the gate of the newest <see cref="RightClickOutcome.GardenGate"/> claim answered.</summary>
    internal Simulation.Garden.GardenGateAnswer LastGateAnswer { get; private set; }

    /// <summary>Whether a timed use is charging (see <see cref="TryBeginUseCharge()"/>).</summary>
    internal bool IsUseCharging { get; private set; }

    /// <summary>
    /// Starts the timed use of the selected item when it declares <see cref="Item.UseSeconds"/>:
    /// holding the button plays a use pose and the use runs only at completion, so letting go
    /// early (<see cref="CancelUseCharge"/>) spends nothing. False for anything else, which uses
    /// on the click or charges a throw, and for an item with nothing to use it on
    /// (<see cref="Item.HasUseTarget"/>: a firestarter aimed at an unfinished pile winds up nothing). A connected
    /// client tells its server the charge began (<see cref="NetIntentKind.UseCharge"/>), so the others see the wind-up.
    /// False unless the world is playing.
    /// </summary>
    internal bool TryBeginUseCharge() => TryBeginUseCharge(LocalPlayer.LocalContext());

    private bool TryBeginUseCharge(PlayerContext player)
    {
        if (!IsPlaying) return false;
        if (IsUseCharging) return true;
        var holder = player.Inventory;
        var id = holder.SelectedBlockId;
        if (id == 0 || holder.SelectedCount <= 0) return false;
        if (ItemRegistry.TryGet(id) is not { } item || item.UseSeconds <= 0f) return false;
        if (!ItemUse.HasUseTarget(item, World.InteractionReach, player)) return false;
        // A bow with nothing to shoot never draws
        if (item.Bow is { } bow && !BowShot.CanDraw(bow, holder, player.IsCreative)) return false;
        IsUseCharging = true;
        _useChargeSeconds = 0f;
        _useItemId = id;
        _useOffhand = holder.OffhandActive;
        Player.StartUseCharge(item.UsePose, holder.OffhandActive, id);
        if (_clientMode)
            _world.Intents.RaiseIntent(WorldIntent.UseCharge(Camera.AimEye, Camera.LastAimDirection, _useOffhand));
        return true;
    }

    /// <summary>
    /// Advances a held timed use; at the selected item's <see cref="Item.UseSeconds"/> the use
    /// runs exactly as a click would have run it. A changed selection cancels the charge.
    /// </summary>
    internal void UpdateUseCharge(float deltaTime)
    {
        if (!IsPlaying) return;
        if (!IsUseCharging) return;
        var seconds = ItemRegistry.TryGet(_useItemId)?.UseSeconds ?? 0f;
        bool stillHeld;
        using (Inventory.UseHand(_useOffhand))
            stillHeld = Inventory.SelectedBlockId == _useItemId && Inventory.SelectedCount > 0;
        if (!stillHeld || seconds <= 0f)
        {
            CancelUseCharge();
            return;
        }

        _useChargeSeconds += Math.Max(0f, deltaTime);
        // A drawn bow holds at full draw until the button is let go (ReleaseUseCharge): its use never runs by itself
        var bow = ItemRegistry.TryGet(_useItemId)?.UsePose == UsePose.Bow;
        if (bow || _useChargeSeconds < seconds)
        {
            Player.UpdateUseCharge(MathUtils.Clamp01(_useChargeSeconds / seconds));
            return;
        }

        // Completed: the use runs now, on the same path a click would have taken
        IsUseCharging = false;
        _forcedHand = _useOffhand;
        var used = false;
        try { used = TryUseSelected(World.InteractionReach); }
        finally { _forcedHand = null; }
        // A use that took effect leaves its mark (a wound strip); one refused at the end just lets the pose go
        if (used) Player.CompleteUseCharge();
        else Player.CancelUseCharge();
        using (Inventory.UseHand(_useOffhand))
            IsHoldSpent |= Inventory.SelectedBlockId != _useItemId || Inventory.SelectedCount <= 0;
    }

    /// <summary>Cancels a held timed use; the item spends nothing. A drawn bow is lowered without a shot, a bandage
    /// half wound comes off again, a meal is put down: whatever the item, a connected client tells its server the use
    /// ended early (the lowering a zero-charge <see cref="NetIntentKind.Shoot"/> stands for), so the others see the
    /// pose end with it instead of running on to the item's full use time.</summary>
    internal void CancelUseCharge()
    {
        if (!IsPlaying) return;
        var lowered = IsUseCharging;
        IsUseCharging = false;
        Player.CancelUseCharge();
        if (lowered && _clientMode)
            _world.Intents.RaiseIntent(WorldIntent.Shoot(Camera.AimEye, Camera.LastAimDirection, 0f, _useOffhand));
    }

    /// <summary>
    /// Lets the button go on a held timed use: a drawn bow shoots at the charge it reached
    /// (<see cref="ThrowAction.ShootFor"/>, a cosmetic copy on a connected client, which sends the release to its
    /// server); any other timed use is cancelled as by <see cref="CancelUseCharge"/>.
    /// </summary>
    internal void ReleaseUseCharge()
    {
        if (!IsPlaying || !IsUseCharging) return;
        if (ItemRegistry.TryGet(_useItemId) is not { Bow: not null } bow)
        {
            CancelUseCharge();
            return;
        }
        var charge01 = MathUtils.Clamp01(_useChargeSeconds / bow.UseSeconds);
        IsUseCharging = false;
        Player.CancelUseCharge();
        // On the move the shot strays from the crosshair; the strayed aim is what the server is told to shoot along
        var context = LocalPlayer.LocalContext();
        context.ViewDirection = AimSpread.Stray(Camera.LastAimDirection, Camera.Velocity, Random.Shared);
        var shot = _world.Throws.ShootFor(context, charge01, _useOffhand);
        _world.Intents.RaiseIntent(WorldIntent.Shoot(Camera.AimEye, context.ViewDirection, shot ? charge01 : 0f, _useOffhand));
        if (!shot) return;
        Camera.NotifyPlayerAction();
        _world.Sounds.Play(SfxLibrary.BowShootGroup);
    }
}
