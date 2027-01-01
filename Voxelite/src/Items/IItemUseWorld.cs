using System.Numerics;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.Items;

/// <summary>
/// What an <see cref="Item"/> override may query and change during <see cref="Item.OnUse"/>.
/// Implemented once by <see cref="WorldItemUse"/>; item code never touches managers directly, so
/// overrides stay headless-testable against a stub. Queries read the live world, effects write
/// it, and the inventory tail (cooldown, durability, spending) runs through the selected slot.
/// </summary>
public interface IItemUseWorld
{
    /// <summary>Scene clock for cooldowns; matches the value items were gated against.</summary>
    double NowSeconds { get; }

    /// <summary>Creative mode: uses succeed without spending stacks.</summary>
    bool IsCreative { get; }

    /// <summary>A uniform roll in 0..1 for a use's success chance (a firestarter's spark).</summary>
    float NextUseRoll();

    /// <summary>
    /// Whether a use's success chance is the server's to roll: a connected client cannot know the server's roll, so
    /// a chance use there only claims the attempt (its delay and wear) and applies nothing; the server's roll decides
    /// and its broadcasts show the outcome. False in singleplayer and on a server, which roll for themselves.
    /// </summary>
    bool DefersChance => false;

    /// <summary>Aims at a fluid surface (sources only, so a bucket never scoops a skirt).</summary>
    bool RaycastFluidSource(float maxDistance, out Vector3 hit);

    /// <summary>Aims at terrain, excluding fluids so a pond hit lands on its floor.</summary>
    bool RaycastSolid(float maxDistance, out Vector3 hit, out Vector3 normal);

    /// <summary>Cell contents with its fluid/state byte.</summary>
    bool TryGetCell(int x, int y, int z, out ushort id, out byte state);

    /// <summary>Block id at a world position; 0 (air) for unloaded chunks.</summary>
    ushort GetBlockAt(Vector3 pos);

    /// <summary>Removes a fluid cell immediately (scoop): the only fluid write that remeshes on
    /// the spot instead of on the next tick.</summary>
    bool ScoopFluidCell(Vector3 pos);

    /// <summary>Places a fluid source immediately (pour).</summary>
    bool PourFluidCell(Vector3 pos, ushort fluidId);

    /// <summary>Grounds one block against a raycast hit face; state rides into the state byte
    /// (a fresh rock pile starts at 1) and <paramref name="placedCell"/> reports the cell that was
    /// filled, which is the hit cell itself when it held a stack the placement took over.</summary>
    bool PlaceBlockAtFace(Vector3 hit, Vector3 normal, ushort blockId, byte state, out Vector3 placedCell);

    /// <summary>Runs after a block went down (sand topples when placed into thin air).</summary>
    void AfterPlaced(Vector3 pos);

    /// <summary>Units in a player-built pile cell (branch piles read state directly, pebbles mix
    /// in the worldgen hash).</summary>
    int PileCountFor(ushort blockId, int x, int y, int z, byte state);

    /// <summary>Obsidian share of a pebble pile cell; 0 for every other pile.</summary>
    int PileSecondaryFor(ushort blockId, int x, int y, int z, byte state);

    /// <summary>Writes a pile cell's unit count.</summary>
    bool SetPileCount(Vector3 pos, byte count);

    /// <summary>How many ingots rest in the ingot pile at the cell.</summary>
    int IngotCountAt(int x, int y, int z);

    /// <summary>Lays one ingot item on the ingot pile block at the cell. A client only predicts the block, so it
    /// reports success without writing: the server's station snapshot brings the contents.</summary>
    bool AddIngotToPile(Vector3 cell, ushort itemId);

    /// <summary>Writes a pebble pile cell's total and obsidian share; other piles ignore the share.</summary>
    bool SetPileComposition(Vector3 pos, ushort blockId, int total, int secondary);

    /// <summary>Drops nothing check for a pour that displaces a fragile block.</summary>
    void UnmarkPlayerPlaced(int x, int y, int z);

    /// <summary>Loot pop for a block displaced by a pour (creative pours drop nothing).</summary>
    void SpawnLoot(ushort blockId, Vector3 pos);

    /// <summary>Lit campfire entity at this cell.</summary>
    bool IsCampfireLit(int x, int y, int z);

    /// <summary>Lights the campfire entity; false when there is none to light.</summary>
    bool IgniteCampfire(int x, int y, int z);

    /// <summary>Whether a block of this id catches fire and burns away (its <c>flammable</c> data).</summary>
    bool BurnsBlock(ushort id);

    /// <summary>Whether a strike at the block in the cell could light it: it is not burning already and nothing with
    /// fire rules of its own owns it (a lit charcoal pile's log). Reads only, so a client finds the same target.</summary>
    bool CanStrikeFire(int x, int y, int z);

    /// <summary>A caught strike at the block in the cell on the face with outward <paramref name="normal"/>: it catches
    /// fire if it burns, else a small flame sits on that face for a few seconds. False when nothing was lit.</summary>
    bool StrikeFire(int x, int y, int z, Vector3 normal);

    /// <summary>Whether this cell belongs to a kiln structure that is unlit and holds fuel, or to a bloomery that is
    /// unlit and holds ore and fuel, so a strike would light it. Any cell of the structure answers for the whole.</summary>
    bool CanIgniteKiln(int x, int y, int z);

    /// <summary>Lights the kiln or bloomery this cell belongs to, spending its first unit of fuel; false when
    /// there is none to light or it is not ready.</summary>
    bool IgniteKiln(int x, int y, int z);

    /// <summary>A fire starter's strike at this cell did not catch: the sparks fizzle out there, heard by everyone
    /// near (<see cref="Audio.SfxLibrary.IgniteFailGroup"/>). Nothing on a client, whose server rolls the spark.</summary>
    void StrikeFizzled(int x, int y, int z);

    /// <summary>Whether what stands in this cell goes off when a spark reaches it: an explosive block, or a barrel with powder
    /// in it (<see cref="Simulation.Explosives.ExplosionManager.ChargeAt"/>).</summary>
    bool IsExplosive(int x, int y, int z);

    /// <summary>Whether an explosive's cell touches fluid, so its fuse is wet and does not catch.</summary>
    bool IsCellSubmerged(int x, int y, int z);

    /// <summary>Clears the cell a primed block vacates.</summary>
    bool RemoveCellForPrime(Vector3 cell);

    /// <summary>Spawns the live primed cube.</summary>
    void SpawnPrimed(Vector3 cell, ushort blockId);

    /// <summary>Neighbors of an edit recompute their fluid levels.</summary>
    void ScheduleFluidAround(Vector3 cell);

    /// <summary>Whether the selected tool instance's use delay has elapsed.</summary>
    bool ToolReady();

    /// <summary>Starts the selected tool instance's use-delay cooldown.</summary>
    void MarkToolUsed(float delaySeconds);

    /// <summary>Spends durability on the selected tool instance; true when it broke.</summary>
    bool DamageTool(int amount = 1);

    /// <summary>Spends one unit from the selected stackable slot.</summary>
    void ConsumeSelected();

    /// <summary>Restores up to <paramref name="amount"/> HP to the player the use runs for (a
    /// bandage), raised by their worn gear's healing bonus (<see cref="Player.PlayerHealth.HealFromItem"/>); false
    /// when they are at full health, so the use is never spent for nothing.</summary>
    bool Heal(int amount);

    /// <summary>Whether <see cref="Heal"/> would restore anything to the player the use runs for: alive and not at
    /// full health. Changes nothing.</summary>
    bool CanHeal { get; }

    /// <summary>Restores <paramref name="share"/> (0..1) of the mana pool to the player the use runs for (a
    /// mana draught); false at a full pool, so the use is never spent for nothing.</summary>
    bool RestoreMana(float share);

    /// <summary>Gives the player the use runs for the drink's status effect; false while they still have it or while
    /// they are dead or immune, so the use is never spent for nothing. A client only predicts the answer: its effects
    /// are the server's mirror.</summary>
    bool Drink(DrinkProfile drink);

    /// <summary>The ml of the liquid <paramref name="material"/> in the vessel in hand, 0 when a vessel is not in hand.</summary>
    int VesselMl(byte material);

    /// <summary>Takes <paramref name="ml"/> of <paramref name="material"/> out of the vessel in hand, which must hold them; an
    /// emptied bucket turns back into the empty one.</summary>
    void DrainVessel(byte material, int ml);

    /// <summary>
    /// Grows what the targeted cell is (ash): the tree it belongs to by a few pulses
    /// (<see cref="SimulationConfig.AshGrowthPulses"/>), through the same reactive growth
    /// path a sapling uses, or the unripe crop it holds by <see cref="FarmingConfig.AshCropStages"/> stages. False when the
    /// cell holds neither (or a ripe crop), so the use is never spent for nothing.
    /// </summary>
    bool Grow(Vector3 cell);

    /// <summary>
    /// Plants a sapling of <paramref name="species"/> on the ground cell the aim hit
    /// (<paramref name="hit"/> is the aimed cell and <paramref name="normal"/> the face; a hit
    /// from above plants on that very cell), through the growth writer's Planted branch, and
    /// schedules it with the world's sapling clock. False where the species cannot root, so the
    /// use is never spent for nothing.
    /// </summary>
    bool PlantTree(string species, Vector3 hit, Vector3 normal);

    /// <summary>
    /// Tills <paramref name="cell"/> into its <c>tillsTo</c> block (<see cref="Farming.Tilling"/>: dirt or grass into
    /// farmland, starting wet or dry by the water around it), breaking a plant on top first. False where nothing tills,
    /// so the hoe is never worn for nothing.
    /// </summary>
    bool Till(Vector3 cell);

    /// <summary>
    /// Wakes the boss <paramref name="entity"/> at the aimed <paramref name="cell"/>, or where the player stands when it is
    /// null (a dragonfly wing's sandworm: the column must be desert, and only one may be alive). A world that simulates spawns it, a
    /// client only judges the same rule as a prediction. False where it cannot be woken, so the use is never
    /// spent for nothing.
    /// </summary>
    bool SummonBoss(string entity, Vector3? cell);

    /// <summary>
    /// Sets up the fixture <paramref name="entity"/> (a training dummy) in front of the face <paramref name="normal"/> of
    /// the aimed cell <paramref name="hit"/>, facing the player the use runs for. A world that simulates spawns it, a
    /// client only judges the same rule as a prediction. False where it does not fit.
    /// </summary>
    bool PlaceEntity(string entity, Vector3 hit, Vector3 normal);

    /// <summary>
    /// Starts reading a map of item <paramref name="mapItem"/> for the player the use runs for: a search for the nearest
    /// <paramref name="place"/> they have not marked (nor, for a tower, conquered). A world holding the seed searches in
    /// the background and, once found, marks it and spends one map (creative none), toasting the player either way; a
    /// client cannot search, so it predicts the read and the server's toasts and inventory snapshot bring the outcome.
    /// False when the read cannot start (one of this player's is still running), so the use claims nothing.
    /// </summary>
    bool MarkPlace(MapPlace place, ushort mapItem);

    /// <summary>
    /// Discovers the waystone a scroll is bound to for the player the use runs for
    /// (<see cref="WaystoneScrolls.TryRead"/>). False, so the scroll is kept, when they know it already or it was lost.
    /// </summary>
    bool DiscoverWaystone(in WaystoneScrollComponent target);

    /// <summary>Gives one <paramref name="itemId"/> to the player the use runs for, in the hand when it is free
    /// (<see cref="UI.InventoryPanel.Inventory.AddToHand"/>).</summary>
    void PutInHand(ushort itemId);
}

/// <summary>Inputs to <see cref="Item.OnUse"/> beyond the world itself: how far the aim reaches
/// and which tool instance is in hand (0 for stackable misc items like flint).</summary>
public sealed class ItemUseContext
{
    public IItemUseWorld World { get; }
    public float MaxDistance { get; }
    public int ToolInstanceId { get; }

    public ItemUseContext(IItemUseWorld world, float maxDistance, int toolInstanceId)
    {
        World = world;
        MaxDistance = maxDistance;
        ToolInstanceId = toolInstanceId;
    }
}
