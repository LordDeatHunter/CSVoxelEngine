using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>What claimed a right-click (<see cref="RightClickAction.TryUseSelected(float, PlayerContext, out RightClickOutcome, bool, bool)"/>).</summary>
public enum RightClickOutcome
{
    /// <summary>Nothing claimed the click.</summary>
    None,
    /// <summary>A campfire, quern, kiln or cast mold took it, or an openable block (a door or trapdoor) flipped.</summary>
    Station,
    /// <summary>A building site took it (<see cref="Simulation.Building.SiteInteraction"/>), once a press.</summary>
    Site,
    /// <summary>The held item's own use took effect (a bucket, a firestarter, a pile, a converter).</summary>
    ItemUse,
    /// <summary>The selected block was placed.</summary>
    Place,
    /// <summary>The held staff cast its selected slot.</summary>
    Cast,
    /// <summary>The held staff began charging its selected slot (<see cref="ChargeCasting"/>): letting go casts it.</summary>
    CastCharge,
    /// <summary>A spell table took it: a local player opens the spell builder (client-side only).</summary>
    SpellTable,

    /// <summary>A chest took it: a local player opens the chest panel on it (<see cref="RightClickAction.LastContainerCell"/>).</summary>
    Container,
    /// <summary>A crafting station (a workbench) took it: a local player opens the [E] panel on its crafting page.</summary>
    Workbench,
    /// <summary>A crouched click on a crafting station that takes upgrades: the local player opens its window of tools
    /// (<see cref="RightClickAction.LastStationToolsCell"/>).</summary>
    StationTools,
    /// <summary>A waystone took it: a local player discovers it and opens the waystone screen (<see cref="RightClickAction.LastWaystoneCell"/>).</summary>
    Waystone,
    /// <summary>A smithing hammer on an anvil holding a metal stack took it: a local player opens the anvil's recipe list
    /// (<see cref="RightClickAction.LastForgeCell"/>).</summary>
    Forge,

    /// <summary>A wrench on a pipe, a stamp mill or a sawmill: the local player opens its side configuration
    /// (<see cref="RightClickAction.LastSideConfigCell"/>).</summary>
    SideConfig,

    /// <summary>An orb table took it with no orb in hand that goes on it: the local player opens its screen
    /// (<see cref="RightClickAction.LastOrbTableCell"/>).</summary>
    OrbTable,
    /// <summary>An empty hand on a smeltery took it: a local player opens its metal list
    /// (<see cref="RightClickAction.LastMetalListCell"/>).</summary>
    MetalList,
    /// <summary>An empty hand on a sign took it: a local player opens it to write
    /// (<see cref="RightClickAction.LastSignCell"/>).</summary>
    Sign,
    /// <summary>A magnifying glass took it: a local player opens its chest search
    /// (<see cref="Simulation.Chests.ChestFilter"/>).</summary>
    ChestFilter,
    /// <summary>A battle tower's roof altar took it: the authoritative side begins the ritual, a client only judges it;
    /// the verdict is in <see cref="RightClickAction.LastAltarVerdict"/>.</summary>
    Altar,
    /// <summary>A Lost Garden's gate took it: the authoritative side turns a key in it or lets it rattle, a client only
    /// answers what its server will; the answer is in <see cref="RightClickAction.LastGateAnswer"/>.</summary>
    GardenGate,
    /// <summary>The held item's timed use began charging (<see cref="RightClickAction.TryBeginUseCharge()"/>); nothing else claimed the click.</summary>
    UseCharge,
    /// <summary>A held or placed lantern opens its fuel list.</summary>
    Lantern,
    /// <summary>Crouch-right-click picks up a placed lantern, if the inventory has room.</summary>
    LanternPickup,
    /// <summary>Nothing in the main hand claimed the click and something in hand guards (a shield in the offhand, a
    /// sword): a local player raises its guard for as long as the button is held. Unclaimed, so no intent is sent.</summary>
    Guard,
    /// <summary>A crucible in hand started (or resumed) a pour into a cast mold
    /// (<see cref="BlockInteractions.LastPourCell"/>): it runs for as long as the button stays held on that mold, so the
    /// local player holds the click there instead of repeating it, and nobody sees a punch.</summary>
    Pour,
    /// <summary>A block in hand aimed at a block with a right-click activation (<see cref="Content.Blocks.BlockActivation"/>)
    /// whose interaction refused the click: the click is spent (nothing happens, no swing) instead of placing the block
    /// against it.</summary>
    Spent,

    /// <summary>The railway took it (track laid or started, a cart set down or got into, a switch turned, a chest cart's
    /// panel asked for, <see cref="Railway.RailClicks.ChestCartClicked"/>); it happens
    /// once a press (<see cref="Railway.RailClicks.TryUse"/>).</summary>
    Rail,

    /// <summary>The electric wires took it (<see cref="Electricity.WireClicks"/>): a wire taken hold of, hung or let go, or one cut
    /// down. It happens once a press, and what it asks of the server is an intent of its own.</summary>
    Wire,

    /// <summary>A sap extractor in hand started a tap on a tap hole (<see cref="Simulation.Tapping.TapInteraction"/>): latex
    /// runs for as long as the button stays held on that hole, so the local player holds the click there instead of
    /// repeating it, and nobody sees a punch.</summary>
    Tap,

    /// <summary>A sap extractor in hand was refused (no container, a full or foreign one, no hole, a dry hole, a young
    /// tree): the warning shows once, and the held button repeats nothing until it is let go.</summary>
    TapRefused,

    /// <summary>A bucket in hand started milking a tamed animal (<see cref="Simulation.Milking.MilkInteraction"/>): the milk
    /// runs for as long as the button stays held on it, so the local player holds the click there instead of repeating
    /// it, and nobody sees a punch.</summary>
    Milk,

    /// <summary>A bucket in hand was refused by an animal (wild, dry, somebody else's) or is full: the warning shows once,
    /// and the held button repeats nothing until it is let go.</summary>
    MilkRefused,
}
