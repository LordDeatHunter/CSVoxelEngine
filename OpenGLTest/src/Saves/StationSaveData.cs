using System.Collections.Generic;

namespace VoxelEngine.Saves;

/// <summary>
/// The JSON shape of a world's <c>stations.json</c> (<see cref="StationSaveCodec"/>): the campfires,
/// querns, kilns and cast molds with their in-progress state. Every field is optional, so an older or
/// hand-edited file degrades field by field instead of failing the load; a cell travels as
/// <c>int[3]</c>. Content is referenced by <see cref="SaveNames"/> name (blocks and items) or molten
/// material file name, never by numeric id; whoever restores the data drops an entry whose name no
/// longer resolves.
/// </summary>
public sealed class StationSaveData
{
    public List<CampfireData>? Campfires { get; set; }
    public List<QuernData>? Querns { get; set; }

    /// <summary>The powered stamp mills and sawmills holding something (plans/TODO.md P-21).</summary>
    public List<MachineData>? Machines { get; set; }

    /// <summary>The machines whose recipe was picked (plans/TODO.md P-21).</summary>
    public List<MachinePickData>? MachinePicks { get; set; }

    /// <summary>The machines whose side roles were set away from the default (plans/TODO.md P-20).</summary>
    public List<SideRoleData>? SideRoles { get; set; }

    /// <summary>The item pipes whose side roles were set away from the default (plans/TODO.md P-20).</summary>
    public List<SideRoleData>? PipeRoles { get; set; }

    /// <summary>The fluid pipes whose side roles were set away from the default (plans/TODO.md P-20).</summary>
    public List<SideRoleData>? FluidPipeRoles { get; set; }

    /// <summary>The alembics, orb tables and gas pipe roles of the arcana.</summary>
    public ArcanaWorksSaveData? ArcanaWorks { get; set; }
    public List<KilnData>? Kilns { get; set; }
    public List<CastData>? Casts { get; set; }

    /// <summary>The bloomeries (iron smelters), keyed by anchor cell.</summary>
    public List<BloomeryData>? Bloomeries { get; set; }

    /// <summary>The coke ovens, keyed by anchor cell.</summary>
    public List<CokeOvenData>? CokeOvens { get; set; }

    /// <summary>The work stations (anvils, fleshing beams, leather tables) with something lying on them.</summary>
    public List<AnvilData>? Anvils { get; set; }

    /// <summary>The barrels with something in them.</summary>
    public List<BarrelData>? Barrels { get; set; }

    /// <summary>The tanning vats of a save from before there were barrels, only ever read
    /// (<see cref="BarrelSaveCodec.FromVat"/>).</summary>
    public List<VatData>? Vats { get; set; }

    /// <summary>The drying racks with something hanging on them.</summary>
    public List<RackData>? Racks { get; set; }

    /// <summary>The chests that have been used (a never-opened ruin chest is not here and re-rolls from its seed).</summary>
    public List<ChestData>? Chests { get; set; }

    /// <summary>The logs standing on stumps.</summary>
    public List<StumpData>? Stumps { get; set; }

    /// <summary>The big machines being built, with the parts in them.</summary>
    public List<Simulation.Building.BuildingSiteData>? BuildingSites { get; set; }

    /// <summary>The tap holes drained below full, with what each has left (<see cref="Simulation.Tapping.TapManager"/>).</summary>
    public List<TapHoleData>? TapHoles { get; set; }

    /// <summary>One drained tap hole, keyed by its cell.</summary>
    public sealed class TapHoleData
    {
        public int[]? Cell { get; set; }

        /// <summary>Milliliters of latex it has left.</summary>
        public float LeftMl { get; set; }
    }

    /// <summary>The ingot piles, each with its ingots in laying order.</summary>
    public List<IngotPileData>? IngotPiles { get; set; }

    /// <summary>One ingot pile, keyed by its cell (see <see cref="Simulation.Ingots.IngotPileManager"/>).</summary>
    public sealed class IngotPileData
    {
        public int[]? Cell { get; set; }

        /// <summary>The ingot items' save names, bottom layer first.</summary>
        public List<string>? Ingots { get; set; }
    }

    /// <summary>The tools lying on the crafting stations.</summary>
    public List<StationToolsData>? StationTools { get; set; }

    /// <summary>One crafting station's tools, keyed by its main cell (see
    /// <see cref="Simulation.WorkStations.StationToolManager"/>).</summary>
    public sealed class StationToolsData
    {
        public int[]? Cell { get; set; }

        /// <summary>Each tool with its wear, by the name of the upgrade it is there.</summary>
        public Dictionary<string, PlayerSaveData.ToolData?>? Tools { get; set; }
    }

    /// <summary>The written signs.</summary>
    public List<SignData>? Signs { get; set; }

    /// <summary>One written sign, keyed by its cell (see <see cref="Simulation.Signs.SignManager"/>).</summary>
    public sealed class SignData
    {
        public int[]? Cell { get; set; }

        /// <summary>Its lines, top first.</summary>
        public List<string?>? Lines { get; set; }

        /// <summary>The side its lines keep to (a <see cref="Simulation.Signs.SignAlign"/> name); null when centered.</summary>
        public string? Align { get; set; }
    }

    /// <summary>The saplings still growing on their own (<see cref="Simulation.SaplingManager"/>).</summary>
    public List<SaplingData>? Saplings { get; set; }

    /// <summary>One growing sapling: its species, root cell and the clock toward its next pulse.</summary>
    public sealed class SaplingData
    {
        public string? Species { get; set; }
        public int[]? Cell { get; set; }
        public float Age { get; set; }
        public float NextSeconds { get; set; }
        public int Pulses { get; set; }
    }

    /// <summary>One log on a stump, keyed by the stump's cell (see <see cref="Simulation.Stumps.StumpManager"/>).</summary>
    public sealed class StumpData
    {
        public int[]? Cell { get; set; }

        /// <summary>The log block's content name.</summary>
        public string? Log { get; set; }

        public float OffsetX { get; set; }
        public float OffsetZ { get; set; }
        public float Yaw { get; set; }

        /// <summary>Axe blows the log has taken toward its split.</summary>
        public int Hits { get; set; }
    }

    public List<Simulation.Lanterns.LanternData>? Lanterns { get; set; }

    /// <summary>The crucibles standing on the ground, with their metal.</summary>
    public List<Simulation.Crucibles.StandingCrucibleData>? StandingCrucibles { get; set; }

    /// <summary>The waystone registry's records (a waystone nobody activated has none).</summary>
    public List<WaystoneData>? Waystones { get; set; }

    /// <summary>The battle towers' floor locks (a tower nobody entered has none and starts sealed).</summary>
    public List<TowerData>? Towers { get; set; }

    /// <summary>The webshot bow's temporary webs still standing (<see cref="Simulation.Dens.TempWebs"/>).</summary>
    public List<TempWebData>? TempWebs { get; set; }

    /// <summary>The desert pyramids' memory (a pyramid nobody entered has none: locked, every sarcophagus asleep).</summary>
    public List<PyramidData>? Pyramids { get; set; }

    /// <summary>The jungle shrines' memory (one nothing happened in has none: shut, its beasts asleep).</summary>
    public List<JungleShrineData>? JungleShrines { get; set; }

    /// <summary>The Lost Gardens whose boss has died or where anything was done (any other has none: locked).</summary>
    public List<GardenData>? Gardens { get; set; }

    /// <summary>The deal of rooms, gates and keys the gardens above were played with
    /// (<see cref="Simulation.Garden.GardenDealUpgrade"/>); 0 in a save from before it was kept.</summary>
    public int GardenDeal { get; set; }

    /// <summary>The Lost Gardens' statues that differ from how they were carved (any other has none).</summary>
    public List<GardenStatueData>? GardenStatues { get; set; }

    /// <summary>The Lost Gardens' puzzles somebody touched (any other has none: as it was laid out).</summary>
    public List<GardenPuzzleData>? GardenPuzzles { get; set; }

    /// <summary>The lit log piles smoldering into charcoal (<see cref="Simulation.Charcoal.CharcoalPileManager"/>).</summary>
    public List<CharcoalPileData>? CharcoalPiles { get; set; }

    /// <summary>The blocks on fire (<see cref="Simulation.Fire.BlockFireManager"/>).</summary>
    public List<BlockFireData>? BlockFires { get; set; }

    /// <summary>Whether <c>/firespread off</c> was set for this world (fire spreads by default).</summary>
    public bool FireSpreadOff { get; set; }

    /// <summary>One burning cell: its clocks, how far its fire may still spread, whether a spell lit it, and the
    /// struck face of a strike's small flame on a block that does not burn (null for a burning block).</summary>
    public sealed class BlockFireData
    {
        public int[]? Cell { get; set; }
        public float Elapsed { get; set; }
        public float Duration { get; set; }
        public int Vigor { get; set; }
        public bool Tame { get; set; }
        public int? Face { get; set; }
    }

    /// <summary>One lit log pile, keyed by the cell it was lit at: its log cells as flat x, y, z triples (the lit cell
    /// first), whether it burns, and its clocks.</summary>
    public sealed class CharcoalPileData
    {
        public int[]? Cell { get; set; }
        public int[]? Logs { get; set; }
        public bool Burning { get; set; }
        public float Progress { get; set; }
        public float TotalSeconds { get; set; }
        public float OpenSeconds { get; set; }
        public float BurnLeft { get; set; }
    }

    /// <summary>The track, its switches and its carts (<see cref="Railway.Saves.RailSaves"/>).</summary>
    public Railway.Saves.RailSaveData? Railway { get; set; }

    /// <summary>The wires and the batteries' charges (<see cref="Electricity.Saves.ElectricSaves"/>).</summary>
    public Electricity.Saves.ElectricSaveData? Electricity { get; set; }

    /// <summary>One jungle shrine's memory, keyed by its placement cell (see
    /// <see cref="Simulation.Shrines.JungleShrineManager"/>). The stones in its bowls are their blocks' states.</summary>
    public sealed class JungleShrineData
    {
        /// <summary>The shrine's placement cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }

        /// <summary>Whether its doors were opened: the way stays open and the shrine is mineable.</summary>
        public bool Opened { get; set; }

        /// <summary>The nests' beasts that have stirred, by their index in the shrine's list; absent = none.</summary>
        public List<int>? Woken { get; set; }
    }

    /// <summary>One desert pyramid's memory, keyed by its placement cell (see
    /// <see cref="Simulation.Pyramids.PyramidManager"/>).</summary>
    public sealed class PyramidData
    {
        /// <summary>The pyramid's placement cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }

        /// <summary>Whether its pharaoh has died: the whole pyramid is mineable.</summary>
        public bool Conquered { get; set; }

        /// <summary>The sarcophagi whose mummy has risen, by their index in the pyramid's list; absent = none.</summary>
        public List<int>? Risen { get; set; }

        /// <summary>The rooms (by index) whose one-shot trap went off (a sand room's hatches, a boulder); absent = none.</summary>
        public List<int>? Sprung { get; set; }
    }

    /// <summary>One Lost Garden that is conquered or on the way to it (see
    /// <see cref="Simulation.Garden.GardenManager"/>).</summary>
    public sealed class GardenData
    {
        /// <summary>The landmass cell and set of the garden's island as <c>int[3]</c> (cellX, cellZ, set).</summary>
        public int[]? Cell { get; set; }

        /// <summary>Whether its boss still lives. A conquered garden needs none of the lists below: everything in it is
        /// finished and open.</summary>
        public bool Unconquered { get; set; }

        /// <summary>The finished rooms, by their index in the layout.</summary>
        public int[]? Rooms { get; set; }

        /// <summary>The rooms whose small key was taken.</summary>
        public int[]? Keys { get; set; }

        /// <summary>The gates that were opened, by their doorway's index.</summary>
        public int[]? Gates { get; set; }

        /// <summary>The beaten mobs of the rooms not finished yet, each as <c>int[2]</c> (room, place in its garrison).</summary>
        public int[][]? Beaten { get; set; }

        /// <summary>What a fight that was still on had left of the boss, as shares of its full health: one, or one a
        /// heart. Absent for a whole boss.</summary>
        public float[]? BossWounds { get; set; }
    }

    /// <summary>What changed about one garden statue (see <see cref="Simulation.Garden.GardenStatues"/>).</summary>
    public sealed class GardenStatueData
    {
        /// <summary>The statue's lower cell as <c>int[3]</c>.</summary>
        public int[]? Cell { get; set; }

        /// <summary>The item in its hands by content name; absent for none.</summary>
        public string? Held { get; set; }

        /// <summary>Whether its hands have closed for good.</summary>
        public bool Sealed { get; set; }

        /// <summary>Where its head is turned to from its body, radians.</summary>
        public float HeadYaw { get; set; }

        /// <summary>Where its head is lifted to, radians.</summary>
        public float HeadPitch { get; set; }
    }

    /// <summary>One puzzle room of a Lost Garden (see <see cref="Simulation.Garden.Puzzles.GardenPuzzles"/>).</summary>
    public sealed class GardenPuzzleData
    {
        /// <summary>The garden's landmass cell and set as <c>int[3]</c> (cellX, cellZ, set).</summary>
        public int[]? Cell { get; set; }

        /// <summary>The room, by its index in the garden's layout.</summary>
        public int Room { get; set; }

        /// <summary>The name of the kind of puzzle it holds; a room that holds another by now starts over.</summary>
        public string? Kind { get; set; }

        /// <summary>Whether it is solved, then what its kind remembers.</summary>
        public byte[]? State { get; set; }
    }

    /// <summary>One temporary web: its cell and the seconds it has left.</summary>
    public sealed class TempWebData
    {
        /// <summary>The web's cell as <c>int[3]</c>.</summary>
        public int[]? Cell { get; set; }

        /// <summary>Seconds of life it had left when saved.</summary>
        public float SecondsLeft { get; set; }
    }

    /// <summary>The spider dens whose broodmother has died (a den whose mother never died has none).</summary>
    public List<DenData>? Dens { get; set; }

    /// <summary>One spider den's memory, keyed by its den cell (see <see cref="Simulation.Dens.SpiderDenManager"/>).</summary>
    public sealed class DenData
    {
        /// <summary>The den's cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }

        /// <summary>When its broodmother last died, on the lighting clock.</summary>
        public double BroodmotherKilledAt { get; set; }
    }

    /// <summary>The igloos whose yeti has died (an igloo whose dweller never died has none).</summary>
    public List<IglooData>? Igloos { get; set; }

    /// <summary>One igloo's memory, keyed by its igloo cell (see <see cref="Simulation.Igloos.IglooDwellers"/>).</summary>
    public sealed class IglooData
    {
        /// <summary>The igloo's cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }

        /// <summary>When its yeti last died, on the lighting clock.</summary>
        public double DwellerKilledAt { get; set; }
    }

    /// <summary>The wasp nests that have lost wasps (a nest with all of them has none).</summary>
    public List<WaspNestData>? WaspNests { get; set; }

    /// <summary>One wasp nest's losses, keyed by its heart's cell (see <see cref="Simulation.Nests.WaspNests"/>).</summary>
    public sealed class WaspNestData
    {
        /// <summary>The heart's cell as <c>int[3]</c>.</summary>
        public int[]? Cell { get; set; }

        /// <summary>How many of its wasps are dead and not replaced yet.</summary>
        public int Lost { get; set; }

        /// <summary>When the next one started to grow, on the lighting clock.</summary>
        public double LostSince { get; set; }
    }

    /// <summary>The forest ents that were slain: their sites stay empty for good.</summary>
    public List<EntData>? Ents { get; set; }

    /// <summary>One slain forest ent (see <see cref="Simulation.Ents.EntGrove"/>).</summary>
    public sealed class EntData
    {
        /// <summary>Its site's cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }
    }

    /// <summary>One battle tower's lock state, keyed by its placement cell (see
    /// <see cref="Simulation.Tower.TowerManager"/>).</summary>
    public sealed class TowerData
    {
        /// <summary>The tower's placement cell as <c>int[2]</c> (cellX, cellZ).</summary>
        public int[]? Cell { get; set; }

        /// <summary>One entry per floor, ground floor first.</summary>
        public List<TowerFloorData>? Floors { get; set; }

        /// <summary>The roof altar's <see cref="Simulation.Tower.TowerAltarState"/> by name; absent = dormant (a save
        /// from before BT-6).</summary>
        public string? Altar { get; set; }

        /// <summary>A ritual's seconds left before the king rises; absent = a full ritual (a save from before it was
        /// kept, or no ritual).</summary>
        public float? RitualLeft { get; set; }

        /// <summary>How far the end of a defeated tower's forcefield and the trembling after it have come, in seconds
        /// (<see cref="Simulation.Tower.TowerRecord.DomeSeconds"/>); absent = not begun.</summary>
        public float? Dome { get; set; }

        /// <summary>The collapse of a defeated tower (BT-8); absent = not started (or a save from before BT-8).</summary>
        public TowerCollapseData? Collapse { get; set; }
    }

    /// <summary>How far a defeated tower's collapse has come (<see cref="Simulation.Tower.TowerCollapse"/>).</summary>
    public sealed class TowerCollapseData
    {
        /// <summary>The main pass's next layer (world y), scanned from the top down; below the tower's bottom = the main pass
        /// is finished; absent = the top.</summary>
        public int? NextY { get; set; }

        /// <summary>Chunk positions as <c>int[3]</c> whose cells were unloaded when the main pass reached them, still to sweep
        /// once they load; absent = none.</summary>
        public List<int[]>? Waiting { get; set; }

        /// <summary>Whether the collapse has finished (permanent: a finished tower is never collapsed again).</summary>
        public bool Done { get; set; }
    }

    /// <summary>One tower floor's lock state.</summary>
    public sealed class TowerFloorData
    {
        /// <summary>Whether each pile's skeleton has risen, in the site's pile order.</summary>
        public bool[]? Raised { get; set; }

        /// <summary>Whether the door sealing this floor from the next has opened (it stays open).</summary>
        public bool DoorOpen { get; set; }

        /// <summary>The spots (<c>[x, y, z]</c>) of the bone piles of bound skeletons that despawned or strayed, each
        /// rising again from where it stood.</summary>
        public List<float[]>? OwedPiles { get; set; }
    }

    /// <summary>One waystone's registry row, keyed by its cell (see <see cref="Simulation.Waystones.WaystoneManager"/>).</summary>
    public sealed class WaystoneData
    {
        public int[]? Cell { get; set; }

        /// <summary>Its name (generated or the first discoverer's rename).</summary>
        public string? Name { get; set; }

        /// <summary>The discoverer id of the first player to activate it: a player name slug, or the local player's marker.</summary>
        public string? Discoverer { get; set; }

        /// <summary>Whether its block has been broken.</summary>
        public bool Lost { get; set; }
    }

    /// <summary>One chest block's contents, keyed by its cell (see <see cref="ChestSaveCodec"/>); also the shape of the
    /// network snapshot a player gets when it opens one.</summary>
    public sealed class ChestData
    {
        public int[]? Cell { get; set; }

        /// <summary>How many slots the chest has.</summary>
        public int? SlotCount { get; set; }

        /// <summary>One entry per non-empty slot.</summary>
        public List<ChestSlotData>? Slots { get; set; }
    }

    /// <summary>One non-empty chest slot: a stackable by name and count, or a tool or gear instance with its components.</summary>
    public sealed class ChestSlotData
    {
        public int? Slot { get; set; }
        public string? Name { get; set; }
        public int? Count { get; set; }

        /// <summary>The instance with its components, for a tool or piece of gear.</summary>
        public PlayerSaveData.ToolData? Instance { get; set; }
    }

    /// <summary>One branch pile with a fire and/or food on it.</summary>
    public sealed class CampfireData
    {
        public int[]? Cell { get; set; }
        public bool Lit { get; set; }
        public float BurnLeft { get; set; }

        /// <summary>The sticks the burning pile holds (0 in an older save: read off the cell).</summary>
        public int Sticks { get; set; }

        /// <summary>The sticks under the burning one that have burned already.</summary>
        public List<ScorchedStickData>? Covered { get; set; }

        /// <summary>The burnt-through stick falling apart, whose ash is still to come.</summary>
        public ScorchedStickData? Crumbling { get; set; }
        public List<CookSlotData>? Slots { get; set; }
    }

    /// <summary>One stick of a campfire by its index from the floor, and the seconds it has left.</summary>
    public sealed class ScorchedStickData
    {
        public int Stick { get; set; }
        public float BurnLeft { get; set; }
    }

    public sealed class CookSlotData
    {
        public string? Input { get; set; }
        public string? Output { get; set; }
        public int Count { get; set; }
        public float TimeLeft { get; set; }
        public float TotalTime { get; set; }
        public bool Done { get; set; }
    }

    /// <summary>One stamp mill or sawmill, keyed by its cell (see <see cref="Simulation.Power.MachineManager"/>).</summary>
    public sealed class MachineData
    {
        public int[]? Cell { get; set; }
        public string? Input { get; set; }
        public int Count { get; set; }

        /// <summary>The further parts of a mix beside <see cref="Input"/> (a stamp mill's black powder parts); absent for
        /// one input.</summary>
        public List<MachinePartData>? Mix { get; set; }

        public float Progress { get; set; }
    }

    /// <summary>One further stack a machine holds for a mix: its content name and how many.</summary>
    public sealed class MachinePartData
    {
        public string? Input { get; set; }
        public int Count { get; set; }
    }

    /// <summary>One machine's picked recipe: its machine kind and the recipe's name (see
    /// <see cref="Simulation.Power.MachineRecipes"/>).</summary>
    public sealed class MachinePickData
    {
        public int[]? Cell { get; set; }
        public string? Kind { get; set; }
        public string? Recipe { get; set; }
    }

    /// <summary>One machine's six side roles (<see cref="Simulation.Logistics.SideRoles.Faces"/> order, each a
    /// <see cref="Simulation.Logistics.SideRole"/>).</summary>
    public sealed class SideRoleData
    {
        public int[]? Cell { get; set; }
        public int[]? Roles { get; set; }

        /// <summary>Each side's port (-1 auto); null when every side works the auto port.</summary>
        public int[]? Ports { get; set; }
    }

    public sealed class QuernData
    {
        public int[]? Cell { get; set; }

        /// <summary>The waiting crushable, null when the quern is empty.</summary>
        public string? Input { get; set; }
        public float Angle { get; set; }
        public bool Spinning { get; set; }

        /// <summary>The <see cref="Content.Stations.HandStationKind"/> of a spinning wheel or a loom; null for a quern.</summary>
        public string? Kind { get; set; }

        /// <summary>How many of the input it holds; null for one.</summary>
        public int? Count { get; set; }

        /// <summary>Whole turns done on them; null for none.</summary>
        public int? Turns { get; set; }
    }

    /// <summary>One kiln structure, keyed by its anchor cell.</summary>
    public sealed class KilnData
    {
        public int[]? Cell { get; set; }
        public string? Anchor { get; set; }
        public int Facing { get; set; }
        public int Fuel { get; set; }
        public string? FuelItem { get; set; }
        public float FuelSeconds { get; set; }
        public bool Lit { get; set; }
        public float BurnLeft { get; set; }

        /// <summary>The crucible standing in the hearth, null when there is none.</summary>
        public string? Crucible { get; set; }

        /// <summary>What that crucible holds (<see cref="CrucibleSaveCodec"/>), null for an empty vessel.</summary>
        public PlayerSaveData.CrucibleData? Contents { get; set; }
        public float MeltLeft { get; set; }

        /// <summary>The molten material a smeltery's faucet pours, null when none is picked.</summary>
        public string? Selected { get; set; }

        /// <summary>The bake chamber's input (<see cref="Simulation.KilnBakeChamber"/>), null when empty.</summary>
        public string? BakeInput { get; set; }
        public int BakeCount { get; set; }
        public float BakeLeft { get; set; }

        /// <summary>What the bake chamber finished and still holds, null when nothing waits.</summary>
        public string? BakeResult { get; set; }
        public int BakeResultCount { get; set; }

        /// <summary>A smeltery's carburizer as [blooms, coke, finished steel blooms], null when empty.</summary>
        public int[]? Carburize { get; set; }
        public float CarburizeProgress { get; set; }

        /// <summary>Milliliters of liquid fuel in a boiler's tank.</summary>
        public int LiquidMl { get; set; }
        public float CarburizeHeat { get; set; }

        /// <summary>Whether a carburizing smeltery's part (the sealed retort) is fitted; absent in a save from before
        /// furnaces took parts, whose smeltery counts as fitted so it keeps working.</summary>
        public bool? Retort { get; set; }
    }

    /// <summary>One bloomery structure, keyed by its anchor cell.</summary>
    public sealed class BloomeryData
    {
        public int[]? Cell { get; set; }
        public string? Anchor { get; set; }
        public int Facing { get; set; }
        public int Ore { get; set; }
        public int Fuel { get; set; }
        public string? FuelItem { get; set; }
        public float FuelSeconds { get; set; }
        public bool Lit { get; set; }
        public float BurnLeft { get; set; }
        public float Heat { get; set; }
        public float UnitProgress { get; set; }

        /// <summary>Finished blooms waiting to be collected.</summary>
        public int Blooms { get; set; }

        /// <summary>The cold metal heating in the fire, by content name; absent when none is.</summary>
        public string? Heating { get; set; }

        /// <summary>How many of <see cref="Heating"/> are still to heat.</summary>
        public int HeatingCount { get; set; }

        /// <summary>Seconds of fire still owed on the piece heating now.</summary>
        public float HeatingLeft { get; set; }

        /// <summary>The hot metal waiting to be collected, by content name; absent when none waits.</summary>
        public string? Heated { get; set; }

        /// <summary>How many of <see cref="Heated"/> wait.</summary>
        public int HeatedCount { get; set; }
    }

    /// <summary>One coke oven, keyed by its anchor cell.</summary>
    public sealed class CokeOvenData
    {
        public int[]? Cell { get; set; }
        public string? Anchor { get; set; }
        public int Facing { get; set; }

        /// <summary>What the chamber holds, by content name; absent when empty.</summary>
        public string? Input { get; set; }
        public int Load { get; set; }
        public string? FuelItem { get; set; }
        public int Fuel { get; set; }
        public float FuelSeconds { get; set; }
        public bool Lit { get; set; }
        public float BurnLeft { get; set; }
        public float Progress { get; set; }

        /// <summary>What a finished batch left, by content name; absent when nothing waits.</summary>
        public string? Result { get; set; }
        public int ResultCount { get; set; }
        public int LiquidMl { get; set; }
    }

    /// <summary>One work station (an anvil, a fleshing beam, a leather table) with something on it. The class and its
    /// JSON names predate the beams and keep the anvil's, so older saves still load.</summary>
    public sealed class AnvilData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }

        /// <summary>The input stacked on the station, by content name; absent with no stack.</summary>
        public string? Metal { get; set; }

        /// <summary>How many of <see cref="Metal"/> are stacked.</summary>
        public int Count { get; set; }

        /// <summary>Only in older saves: scraped hides that waited on a beam for salt, by the salted hide's name. They
        /// load as the raw hides they were.</summary>
        public string? Finished { get; set; }

        /// <summary>How many of <see cref="Finished"/> wait.</summary>
        public int FinishedCount { get; set; }

        /// <summary>The second input stacked beside the stack (a chain piece's lining), by content name; absent when
        /// none is.</summary>
        public string? Extra { get; set; }

        /// <summary>How many of <see cref="Extra"/> are stacked.</summary>
        public int ExtraCount { get; set; }

        /// <summary>The result the station last finished, by content name, which a trip hammer on it picks again; absent
        /// when none.</summary>
        public string? Repeat { get; set; }

        /// <summary>The result of the recipe picked for the stack, by content name; absent when none is.</summary>
        public string? Selected { get; set; }

        /// <summary>Hammer hits the picked recipe has taken.</summary>
        public int Hits { get; set; }

        /// <summary>Seconds until the next hit counts.</summary>
        public float Cooldown { get; set; }
    }

    /// <summary>One barrel with something in it.</summary>
    public sealed class BarrelData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }
        public BarrelContentsData? Contents { get; set; }
    }

    /// <summary>What is in a barrel, placed or carried (<see cref="BarrelSaveCodec"/>).</summary>
    public sealed class BarrelContentsData
    {
        /// <summary>Milliliters by the liquid's content name; null for a dry barrel.</summary>
        public Dictionary<string, int>? Liquids { get; set; }

        /// <summary>The items in it; null for none.</summary>
        public List<PlayerSaveData.StackData>? Items { get; set; }

        /// <summary>How far the running recipe is, 0..1.</summary>
        public float Progress { get; set; }
    }

    /// <summary>One tanning vat of an older save.</summary>
    public sealed class VatData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }

        /// <summary>Whether it holds water.</summary>
        public bool Water { get; set; }

        /// <summary>Tannin units in it.</summary>
        public int Bark { get; set; }

        /// <summary>The batch's input, which names its bath, by content name; absent in a save from before the vat had
        /// baths (its batch is the vat's own) and while it holds neither a batch nor a result.</summary>
        public string? Input { get; set; }

        /// <summary>Inputs in the batch.</summary>
        public int Hides { get; set; }

        /// <summary>Seconds the batch has tanned.</summary>
        public float Progress { get; set; }

        /// <summary>Finished result waiting to be collected.</summary>
        public int Leather { get; set; }
    }

    /// <summary>One drying rack with something hanging on it.</summary>
    public sealed class RackData
    {
        public int[]? Cell { get; set; }
        public string? Block { get; set; }

        /// <summary>What was hung on each peg, by content name; null for a bare one.</summary>
        public string?[]? Hung { get; set; }

        /// <summary>Seconds each has dried.</summary>
        public float[]? Seconds { get; set; }

        /// <summary>How much catalyst (salt) was rubbed into each; absent in a save from before racks took any.</summary>
        public int[]? Catalyst { get; set; }
    }

    /// <summary>One mold cell holding a pour, its recipe named by mold block and material.</summary>
    public sealed class CastData
    {
        public int[]? Cell { get; set; }
        public string? Mold { get; set; }
        public string? Material { get; set; }
        public int FilledMl { get; set; }
        public bool Cooling { get; set; }
        public float CoolLeft { get; set; }
        public bool Done { get; set; }
    }
}
