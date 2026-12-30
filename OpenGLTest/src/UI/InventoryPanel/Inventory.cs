using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction.Upgrades;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.Hud;
using VoxelEngine.Simulation.Dungeons;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// The player's belongings: three category pools plus a 10-slot hotbar of references into
/// them. Blocks and misc items stack per id; an item with a state of its own (a bucket, a hoe, a lantern) is an
/// individual instance that morphs in place, so a bucket scooped in one slot becomes a water bucket in every slot
/// holding that instance. How an id is stored (<see cref="CategoryOf"/>) and whose room it takes
/// (<see cref="RoomOf"/>, always the panel tab that lists it) are separate: a pickaxe is a counted stack in the tools'
/// room, a lantern an instance in the blocks' room.
///
/// Pickups go through <see cref="Add"/>, which refuses what does not fit — the caller must
/// leave a refused drop on the ground (see <see cref="CanAccept"/>). A new survival player
/// spawns with nothing (<see cref="Empty"/>), and finds what to carry from the world; in
/// creative mode the panel browses every item and grants it on click. The test/dev constructor
/// stock (50 of every block plus a bucket, the copper tools, a compass, an obsidian dagger, a
/// multiblock converter and a few station materials) is what tests and DevStudio open
/// with; a saved inventory replaces whatever the pool held wholesale through <see cref="Import"/>,
/// and <see cref="Export"/> is its save-side twin.
/// </summary>
public class Inventory
{
    /// <summary>Hotbar slots along the bottom, switched with 1-10 / scroll.</summary>
    public const int SlotCount = 10;

    /// <summary>The slot index that names the offhand wherever a hotbar slot index goes (the slot readers, the equip,
    /// clear and move calls and their intents); it is never a valid selection.</summary>
    public const int OffhandIndex = SlotCount;

    /// <summary>The room of each panel tab: every stacked unit and every instance the tab lists counts against it.</summary>
    public const int BlockCapacity = 2048;
    public const int ToolCapacity = 32;
    public const int MiscCapacity = 2048;

    /// <summary>Gear instances a player carries (see <see cref="GearConfig.GearCapacity"/>); worn pieces count.</summary>
    public const int GearCapacity = GearConfig.GearCapacity;

    private readonly Dictionary<ushort, int> _blocks = new();
    // The ids this player has obtained (the look-at label's "Unknown" rule); filled by Add and
    // saved as names like every other pool
    private readonly HashSet<ushort> _known = [];
    // The spell part keys (<kind>/<name>) this player knows; saved by key in player.json and synced in
    // the inventory snapshot
    private readonly HashSet<string> _knownParts = new(StringComparer.Ordinal);
    private readonly Dictionary<ushort, int> _misc = new();

    // One entry per tool; InstanceId is handed out increasing and never reused, so a
    // hotbar slot can name its instance and dead references are detectable
    private readonly List<ItemStack> _tools = [];
    private int _nextToolInstance = 1;
    // No positive int follows int.MaxValue. Persist this marker so removing the highest live
    // instance cannot make an old identity available again after a reload.
    internal const int ExhaustedInstanceId = int.MinValue;

    private readonly HotbarSlot[] _hotbar = new HotbarSlot[SlotCount];

    /// <summary>What the player wears; the worn pieces are instances in the Gear pool.</summary>
    public Equipment Equipment { get; }

    /// <summary>The waystones this player has discovered; saved in <c>player.json</c> and synced in the inventory
    /// snapshot like the known spell parts.</summary>
    public DiscoveredWaystones Waystones { get; } = new();

    /// <summary>The battle towers this player has marked with a tower map; saved and synced like <see cref="Waystones"/>.</summary>
    public PlaceMarks TowerMarks { get; } = new();

    /// <summary>The volcanoes this player has marked with a volcano map; saved and synced like <see cref="Waystones"/>.</summary>
    public PlaceMarks VolcanoMarks { get; } = new();

    /// <summary>The desert pyramids this player has marked with pyramid maps, at their entrance tunnels' mouths.</summary>
    public PlaceMarks PyramidMarks { get; } = new();

    /// <summary>The Lost Gardens this player has marked with lost garden maps, before their mouths.</summary>
    public PlaceMarks GardenMarks { get; } = new();

    /// <summary>The spider dens this player has marked with den maps, over their heart chests.</summary>
    public PlaceMarks DenMarks { get; } = new();

    /// <summary>This player's marks of one kind of place (<see cref="TowerMarks"/>, <see cref="VolcanoMarks"/>,
    /// <see cref="PyramidMarks"/>, <see cref="GardenMarks"/>, <see cref="DenMarks"/>).</summary>
    public PlaceMarks MarksOf(MapPlace place) => place switch
    {
        MapPlace.Tower => TowerMarks,
        MapPlace.Pyramid => PyramidMarks,
        MapPlace.LostGarden => GardenMarks,
        MapPlace.Den => DenMarks,
        _ => VolcanoMarks,
    };

    /// <summary>The dungeons this player has come near and marked on their map; saved and synced like
    /// <see cref="Waystones"/>.</summary>
    public DungeonMarks DungeonMarks { get; } = new();

    /// <summary>The creature kinds (entity file names) this player has hit or studied, which the Field Guide lists
    /// (<c>CreatureDiscovery</c>); saved and synced like <see cref="Waystones"/>.</summary>
    public VersionedSet<string> Creatures { get; } = new();

    // The same instances, handed to the static helpers that work on this inventory
    // (InventoryCrafting, InventorySaveCodec); state lives only here
    internal List<ItemStack> Tools => _tools;
    internal Dictionary<ushort, int> Blocks => _blocks;
    internal Dictionary<ushort, int> Misc => _misc;
    internal HashSet<ushort> Known => _known;
    internal HotbarSlot[] Hotbar => _hotbar;
    internal int NextToolInstance { get => _nextToolInstance; set => _nextToolInstance = value; }

    /// <summary>Which hotbar slot is in hand; always a valid index.</summary>
    public int SelectedIndex { get; private set; }

    /// <summary>What sits in the offhand slot beside the hotbar; same reference form as a hotbar slot.</summary>
    public HotbarSlot Offhand { get; internal set; }

    /// <summary>True while a use runs for the offhand (see <see cref="UseHand"/>): the <c>Selected*</c> readers and
    /// <see cref="ConsumeSelected"/> then address the offhand slot instead of the selected hotbar slot.</summary>
    public bool OffhandActive { get; private set; }

    /// <summary>Runs a use for the offhand or the main hand until the returned scope is disposed.</summary>
    public HandScope UseHand(bool offhand) => new(this, offhand);

    internal bool SetOffhandActive(bool value)
    {
        var previous = OffhandActive;
        OffhandActive = value;
        return previous;
    }

    /// <summary>Block or item id in the selected hotbar slot, or 0 when it is empty.</summary>
    public ushort SelectedBlockId => OffhandActive ? OffhandId : IdAt(SelectedIndex);

    public int SelectedCount => OffhandActive ? OffhandCount : CountAt(SelectedIndex);

    /// <summary>Tool instance in the selected slot, or 0 when it holds no live tool.</summary>
    public int SelectedToolInstance => OffhandActive ? OffhandToolInstance : ToolInstanceAt(SelectedIndex);

    /// <summary>Id shown in the offhand, or 0 when it is empty or its tool is gone.</summary>
    public ushort OffhandId => IdOf(Offhand);

    /// <summary>Count shown in the offhand: the pool total for stackables, 1 for a live tool, else 0.</summary>
    public int OffhandCount => CountOf(Offhand);

    public int OffhandToolInstance => ToolInstanceOf(Offhand);

    /// <summary>The item in the selected hotbar slot (the main hand) while it holds any, else null, whichever hand
    /// <see cref="UseHand"/> currently points the <c>Selected*</c> readers at.</summary>
    public Item? MainHandItem => IdAt(SelectedIndex) is var id and not 0 && CountAt(SelectedIndex) > 0
        ? ItemRegistry.TryGet(id) : null;

    /// <summary>Whether the offhand may act at all: false while the selected hotbar item takes both hands
    /// (<see cref="Item.TwoHanded"/>), which disables the offhand's use, throw, light and drawn item. The one rule every
    /// offhand consumer reads, singleplayer, a client's prediction and the server alike.</summary>
    public bool OffhandUsable => MainHandItem is not { TwoHanded: true };

    /// <summary>The item in the offhand while it holds any, else null.</summary>
    public Item? OffhandItem => OffhandId != 0 && OffhandCount > 0 ? ItemRegistry.TryGet(OffhandId) : null;

    /// <summary>The item in hand: the selected slot's item while it holds any, else null (a bare
    /// hand). What mining, attacks and uses read for the player holding this inventory.</summary>
    public Item? HeldItem => SelectedBlockId != 0 && SelectedCount > 0 ? ItemRegistry.TryGet(SelectedBlockId) : null;

    public HotbarSlot SlotAt(int index) => Raw(index);

    // The slot an index names: a hotbar slot (wrapped) or, for OffhandIndex, the offhand
    private HotbarSlot Raw(int index) => index == OffhandIndex ? Offhand : _hotbar[Wrap(index)];

    /// <summary>
    /// Whether the selected slot holds a block that can actually be placed. Pure items
    /// (see <see cref="ItemRegistry"/>) are collected but never placed.
    /// </summary>
    public bool CanPlaceSelected => SelectedBlockId != 0 && SelectedCount > 0 && !ItemRegistry.IsItem(SelectedBlockId);

    /// <summary>Pool an id stores into, or null when it is not collectable (air, fluids,
    /// blocks without an item form, unknown ids). Whose room it takes is <see cref="RoomOf"/>.</summary>
    public static InventoryCategory? CategoryOf(ushort id)
    {
        if (id == 0) return null;
        if (BlockType.ById[id] is { } block)
            return block is { HasItem: true, Fluid: false }
                ? block.KeepsContents ? InventoryCategory.Tools : InventoryCategory.Blocks : null;
        return ItemRegistry.TryGet(id)?.StorageCategory;
    }

    /// <summary>Whether an id is held as separate instances (a tool or gear piece) rather than as a counted stack.</summary>
    public static bool IsInstanceKind(ushort id) =>
        CategoryOf(id) is InventoryCategory.Tools or InventoryCategory.Gear;

    /// <summary>The category whose room a unit or instance of an id takes, which is the tab that lists it
    /// (<see cref="Item.TabCategory"/>), or null when it is not collectable. Everything that asks whether something fits
    /// asks this, never <see cref="CategoryOf"/>.</summary>
    public static InventoryCategory? RoomOf(ushort id) =>
        CategoryOf(id) is { } pool ? ItemRegistry.TryGet(id)?.TabCategory ?? pool : null;

    public static int CapacityOf(InventoryCategory category) => category switch
    {
        InventoryCategory.Blocks => BlockCapacity,
        InventoryCategory.Tools => ToolCapacity,
        InventoryCategory.Misc => MiscCapacity,
        InventoryCategory.Gear => GearCapacity,
        _ => 0,
    };

    /// <summary>The room taken in a category: every stacked unit and instance whose <see cref="RoomOf"/> it is. An
    /// inventory saved under wider rules may hold more than <see cref="CapacityOf"/>; it then takes no more of it.</summary>
    public int UsedOf(InventoryCategory category) => category switch
    {
        InventoryCategory.Blocks => _blocks.Values.Sum() + InstancesIn(category),
        InventoryCategory.Misc or InventoryCategory.Tools => StackedIn(category) + InstancesIn(category),
        InventoryCategory.Gear => InstancesIn(category),
        _ => 0,
    };

    // The units of the misc stacks (materials and stackable tools alike) that take the category's room
    private int StackedIn(InventoryCategory category)
    {
        var used = 0;
        foreach (var (id, count) in _misc)
            if (ItemRegistry.TryGet(id)?.TabCategory == category) used += count;
        return used;
    }

    internal int InstancesIn(InventoryCategory category) => _tools.Count(t => t.Item.TabCategory == category);

    /// <summary>Whether a pickup of this id would fit (one unit, or one instance for tools).</summary>
    public bool CanAccept(ushort id)
    {
        return RoomOf(id) is { } room && UsedOf(room) < CapacityOf(room)
            && (!IsInstanceKind(id) || _nextToolInstance != ExhaustedInstanceId);
    }

    /// <summary>How many of <paramref name="id"/> a pickup could still credit (units for a stackable, instances for a
    /// tool or gear): what a pile's partial pickup takes. 0 for an id with no pool or a full one.</summary>
    public int RoomFor(ushort id)
    {
        if (!CanAccept(id)) return 0;
        var room = RoomOf(id)!.Value;
        return CapacityOf(room) - UsedOf(room);
    }

    /// <summary>Credits as many of <paramref name="count"/> <paramref name="id"/> as there is room for
    /// (<see cref="RoomFor"/>, see <see cref="Add"/>) and returns how many went in: the caller drops the rest as one
    /// pile, so a spill that only partly fits is never lost or doubled.</summary>
    public int AddUpTo(ushort id, int count, bool autoEquip = true)
    {
        var take = Math.Min(count, RoomFor(id));
        return take > 0 && Add(id, take, autoEquip) ? take : 0;
    }

    /// <summary>
    /// Credits picked-up blocks or items to their pool (the HUD pops every hotbar slot whose
    /// count rose, see <see cref="HotbarPickupPop"/>). Tools arrive as new instances.
    /// Returns false for an id with no pool, or when its pool is full — the caller must
    /// leave the drop on the ground.
    /// A pickup of an id the pools hold none of yet auto-equips into the first empty
    /// hotbar slot, when there is one, so a new find is immediately in hand; a grant the player
    /// clicked in the panel passes <paramref name="autoEquip"/> false, since only a slot click or a
    /// drop puts it on the hotbar.
    /// </summary>
    public bool Add(ushort id, int amount = 1, bool autoEquip = true)
    {
        if (!AddToPool(id, amount, autoEquip)) return false;
        MarkKnown(id);
        Gained?.Invoke(id);
        return true;
    }

    /// <summary>
    /// Raised with the id after every successful <see cref="Add"/> or <see cref="AddInstance"/> (a pickup, a
    /// crafted result, a chest or station take, a grant), never by <see cref="Import"/>: the quest log's
    /// "obtain" check listens here instead of polling the pools.
    /// </summary>
    public event Action<ushort>? Gained;

    private bool AddToPool(ushort id, int amount, bool autoEquip)
    {
        var category = CategoryOf(id);
        if (!category.HasValue || amount <= 0) return false;
        var room = RoomFor(id);
        if (room <= 0) return false;

        switch (category.Value)
        {
            case InventoryCategory.Tools:
            case InventoryCategory.Gear:
                var newTool = CountFor(id) == 0;
                var firstNewIndex = _tools.Count;
                var take = (int)Math.Min(Math.Min(room, amount), (long)int.MaxValue - _nextToolInstance + 1);
                for (var i = 0; i < take; i++)
                    _tools.Add(new ItemStack(AllocateInstanceId(), id));
                if ((newTool || LanternState.IsLantern(id)) && autoEquip && category.Value == InventoryCategory.Tools)
                    EquipNewTool(_tools[firstNewIndex].InstanceId);
                return true;
            default:
            {
                var store = category.Value == InventoryCategory.Blocks ? _blocks : _misc;
                var fresh = store.GetValueOrDefault(id) <= 0;
                var n = Math.Min(room, amount);
                store[id] = CountFor(id) + n;
                if (fresh && autoEquip)
                    EquipNewStackable(id);
                return true;
            }
        }
    }

    /// <summary>
    /// Removes up to <paramref name="count"/> units of a stackable (block or misc) id from its pool and returns how many
    /// went, clearing the hotbar slots that showed it when the last unit goes. 0 for an id with no stackable pool.
    /// </summary>
    public int Remove(ushort id, int count)
    {
        var store = StoreOf(id);
        if (store == null || count <= 0) return 0;
        var have = store.GetValueOrDefault(id);
        var taken = Math.Min(have, count);
        if (taken <= 0) return 0;
        if (taken == have)
        {
            store.Remove(id);
            ClearSlotsShowing(id);
        }
        else store[id] = have - taken;
        return taken;
    }

    /// <summary>
    /// <see cref="Add"/> for a unit lifted by a right-click (an ingot off a pile): it lands in the selected hotbar slot
    /// when that is empty and no other hotbar slot already shows the id, so it is in the hand at once, otherwise it
    /// equips like any pickup. False, changing nothing, when its pool is full.
    /// </summary>
    public bool AddToHand(ushort id)
    {
        if (IdAt(SelectedIndex) != 0 || ShownInHotbar(id)) return Add(id);
        if (!Add(id, autoEquip: false)) return false;
        EquipStackable(SelectedIndex, id);
        return true;
    }

    private bool ShownInHotbar(ushort id)
    {
        for (var i = 0; i < SlotCount; i++)
            if (IdAt(i) == id) return true;
        return false;
    }

    /// <summary>
    /// Takes in a tool, piece of gear or restored misc instance that lives elsewhere (such as a chest slot), keeping
    /// every component it carries. It takes the room of its own tab. Survival ground pickups pass autoEquip to equip lanterns
    /// and filled barrels into an empty hotbar slot. False, changing nothing, when that room is full or its category cannot be an instance.
    /// </summary>
    public bool AddInstance(ItemStack template, bool autoEquip = false)
    {
        var category = CategoryOf(template.DefinitionId);
        if (category is not (InventoryCategory.Tools or InventoryCategory.Misc or InventoryCategory.Gear))
            return false;
        var room = template.Item.TabCategory;
        if (UsedOf(room) >= CapacityOf(room) || _nextToolInstance == ExhaustedInstanceId)
            return false;
        _known.Add(template.DefinitionId);
        _tools.Add(template.CloneAs(AllocateInstanceId()));
        if (autoEquip && (LanternState.IsLantern(template.DefinitionId) || BlockType.ById[template.DefinitionId] is { FilledFormOf: not 0 }))
            EquipNewTool(_tools[^1].InstanceId);
        Gained?.Invoke(template.DefinitionId);
        return true;
    }

    /// <summary>The instance taken in last (a tool, piece of gear or misc instance), 0 when there is none.</summary>
    internal int NewestInstance => _tools.Count > 0 ? _tools[^1].InstanceId : 0;

    internal int AllocateInstanceId()
    {
        var id = _nextToolInstance;
        _nextToolInstance = id == int.MaxValue ? ExhaustedInstanceId : id + 1;
        return id;
    }

    /// <summary>
    /// <see cref="AddInstance"/> for a block lifted by a right-click (a lantern, a standing crucible): the instance lands
    /// straight in the hand, in the selected hotbar slot when that is empty (else the first empty one), without
    /// switching the selection. False, changing nothing, when its pool is full.
    /// </summary>
    public bool AddLifted(ItemStack template)
    {
        if (!AddInstance(template)) return false;
        var lifted = _tools[^1];
        if (CategoryOf(lifted.DefinitionId) != InventoryCategory.Tools) return true;
        var slot = IdAt(SelectedIndex) == 0 ? SelectedIndex : FirstEmptySlot();
        if (slot >= 0)
            EquipTool(slot, lifted.InstanceId);
        return true;
    }

    /// <summary>
    /// Credits one piece of loot gear that rolled <paramref name="rolled"/> (see <see cref="GearRoller"/>): a new
    /// gear instance carrying its rarity and modifiers and the name they earned. False for a non-gear id or a full
    /// gear pool, in which case nothing is added.
    /// </summary>
    public bool AddRolledGear(ushort id, in RolledGear rolled)
    {
        if (ItemRegistry.TryGet(id) is not GearItem gear || !Add(id)) return false;
        var stack = _tools[^1];
        stack.Set(rolled.Modifiers);
        if (rolled.Name != gear.Name) stack.Rename(rolled.Name);
        return true;
    }

    /// <summary>
    /// Morphs a tool instance into another item (a bucket scooped full, a water bucket
    /// poured out). Hotbar slots name the instance, so every slot holding it flips together.
    /// </summary>
    public bool MorphTool(int instanceId, ushort toId)
    {
        var stack = _tools.FirstOrDefault(t => t.InstanceId == instanceId);
        if (stack == null) return false;
        var item = ItemRegistry.TryGet(toId);
        if (item == null) return false;
        stack.SetItem(item);
        _known.Add(toId);
        // A bucket filled is a filled bucket gained: an obtain quest on it counts
        Gained?.Invoke(toId);
        return true;
    }

    /// <summary>Hotbar slot holding a tool instance, or -1 when no slot does (the tool broke).</summary>
    public int SlotOfTool(int instanceId)
    {
        for (var i = 0; i < _hotbar.Length; i++)
            if (_hotbar[i] is { IsTool: true } slot && slot.ToolInstance == instanceId)
                return i;
        return -1;
    }

    /// <summary>
    /// Drops a tool instance from the pool and empties every hotbar slot holding it
    /// (thrown tools leave no ghost behind).
    /// </summary>
    public bool RemoveTool(int instanceId)
    {
        var index = _tools.FindIndex(t => t.InstanceId == instanceId);
        if (index < 0) return false;
        _tools.RemoveAt(index);
        Equipment.Forget(instanceId);
        ClearSlotsHolding(instanceId);
        return true;
    }

    /// <summary>Empties every hotbar slot, and the offhand, that holds the instance; it stays in its pool.</summary>
    internal void ClearSlotsHolding(int instanceId)
    {
        for (var i = 0; i < _hotbar.Length; i++)
            if (_hotbar[i] is { IsTool: true } slot && slot.ToolInstance == instanceId)
                _hotbar[i] = HotbarSlot.Empty;
        if (Offhand is { IsTool: true } offhand && offhand.ToolInstance == instanceId)
            Offhand = HotbarSlot.Empty;
    }

    /// <summary>
    /// Removes every unit or instance of an id and empties the hotbar slots that showed it.
    /// The creative catalog's clear button uses this; false when nothing was held.
    /// </summary>
    public bool RemoveAll(ushort id)
    {
        var instances = _tools.Where(t => t.DefinitionId == id)
            .Select(t => t.InstanceId)
            .ToArray();
        var removed = false;
        foreach (var instance in instances)
            removed |= RemoveTool(instance);

        var store = StoreOf(id);
        if (store?.Remove(id) == true)
        {
            ClearSlotsShowing(id);
            removed = true;
        }
        return removed;
    }

    /// <summary>Spends one unit from the selected slot. Tools are never spent — they morph.
    /// When the last unit goes, every hotbar slot showing it is cleared rather than left
    /// displaying a zero count.</summary>
    public bool ConsumeSelected()
    {
        var slot = OffhandActive ? Offhand : _hotbar[SelectedIndex];
        if (slot.IsTool) return false;
        if (slot.Id == 0 || CountFor(slot.Id) <= 0) return false;

        var id = slot.Id;
        var store = StoreOf(id);
        if (store == null) return false;
        var left = store[id] - 1;
        if (left <= 0)
        {
            store.Remove(id);
            ClearSlotsShowing(id);
        }
        else store[id] = left;
        return true;
    }

    public void Select(int index) => SelectedIndex = Wrap(index);

    /// <summary>
    /// Moves the selection by whole scroll wheel steps (<see cref="Widgets.WheelSteps"/>). Scrolling up (positive)
    /// walks left along the hotbar, matching the usual "previous item" feel, and the selection wraps.
    /// </summary>
    public void Scroll(int steps) => Select(SelectedIndex - steps);

    /// <summary>
    /// Points a hotbar slot at a stackable id. Clicking the id the slot already shows
    /// clears it (toggle off); anything else overwrites.
    /// </summary>
    public void EquipStackable(int hotbarIndex, ushort id) =>
        Put(hotbarIndex, Raw(hotbarIndex) is { IsTool: false } slot && slot.Id == id && id != 0
            ? HotbarSlot.Empty
            : new HotbarSlot(false, id, 0));

    /// <summary>
    /// Points a hotbar slot at one tool or gear instance. Clicking the instance the slot already
    /// holds clears it. A worn piece comes off first: it is worn or on the hotbar, never both.
    /// Returns false when the instance is gone (the slot is cleared).
    /// </summary>
    public bool EquipTool(int hotbarIndex, int instanceId)
    {
        if (Raw(hotbarIndex) is { IsTool: true } slot && slot.ToolInstance == instanceId)
        {
            Put(hotbarIndex, HotbarSlot.Empty);
            return true;
        }
        var alive = LiveTool(instanceId) != null;
        if (alive) Equipment.Forget(instanceId);
        Put(hotbarIndex, alive ? new HotbarSlot(true, 0, instanceId) : HotbarSlot.Empty);
        return alive;
    }

    public void ClearSlot(int hotbarIndex) => Put(hotbarIndex, HotbarSlot.Empty);

    // Writes the slot an index names (see Raw)
    private void Put(int index, HotbarSlot slot)
    {
        if (index == OffhandIndex) Offhand = slot;
        else _hotbar[Wrap(index)] = slot;
    }

    /// <summary>Swaps the selected hotbar slot with the offhand (the swap-hands key). An empty pair changes nothing.</summary>
    public bool SwapHands()
    {
        if (Offhand.IsEmpty && _hotbar[SelectedIndex].IsEmpty) return false;
        (Offhand, _hotbar[SelectedIndex]) = (_hotbar[SelectedIndex], Offhand);
        return true;
    }

    /// <summary>
    /// Moves what a hotbar slot (or the offhand, by <see cref="OffhandIndex"/>) shows into another slot and swaps it with what that slot held: the destination's
    /// previous contents go to the source (an empty destination leaves the source empty). Items stay in their pools.
    /// False, changing nothing, when the source shows nothing or both are the same slot.
    /// </summary>
    public bool MoveSlot(int fromIndex, int toIndex)
    {
        var from = fromIndex == OffhandIndex ? OffhandIndex : Wrap(fromIndex);
        var to = toIndex == OffhandIndex ? OffhandIndex : Wrap(toIndex);
        if (from == to || Raw(from).IsEmpty) return false;
        (var source, var target) = (Raw(from), Raw(to));
        Put(from, target);
        Put(to, source);
        return true;
    }

    /// <summary>Id shown in a hotbar slot, or 0 when it is empty or its tool is gone.</summary>
    public ushort IdAt(int index) => IdOf(Raw(index));

    private ushort IdOf(HotbarSlot slot)
    {
        if (slot.IsTool)
            return LiveTool(slot.ToolInstance)?.DefinitionId ?? 0;
        return slot.Id;
    }

    /// <summary>
    /// Count shown in a hotbar slot: the pool total for stackables (shared across slots),
    /// 1 for a live tool, 0 for empty or orphaned slots.
    /// </summary>
    public int CountAt(int index) => CountOf(Raw(index));

    private int CountOf(HotbarSlot slot)
    {
        if (slot.IsTool)
            return LiveTool(slot.ToolInstance) != null ? 1 : 0;
        return CountFor(slot.Id);
    }

    public int ToolInstanceAt(int index) => ToolInstanceOf(Raw(index));

    private int ToolInstanceOf(HotbarSlot slot)
    {
        if (!slot.IsTool) return 0;
        return LiveTool(slot.ToolInstance) != null ? slot.ToolInstance : 0;
    }

    // The slot readers above run for every hotbar slot every frame (the hotbar draw, the HUD's
    // pickup pop), so they look the instance up with a plain loop rather than a capturing lambda.
    private ItemStack? LiveTool(int instanceId)
    {
        for (var i = 0; i < _tools.Count; i++)
            if (_tools[i].InstanceId == instanceId)
                return _tools[i];
        return null;
    }

    /// <summary>
    /// Whether any hotbar slot shows this id — equipped, whether selected or not. Used by
    /// the HUD compass, which is visible while its item sits anywhere on the hotbar.
    /// </summary>
    public bool ContainsInHotbar(ushort id)
    {
        if (id == 0) return false;
        for (var i = 0; i < SlotCount; i++)
            if (IdAt(i) == id)
                return true;
        return false;
    }

    /// <summary>
    /// Selects the hotbar slot already showing <paramref name="id"/>, or equips it into the selected slot. A creative
    /// player needs to own none of it: a block it holds none of is granted one first, so the slot can place it (creative
    /// placing spends nothing). The grant shows in the selected slot alone, never in the first empty one too.
    /// </summary>
    public bool PickBlock(ushort id, bool creative = false)
    {
        if (id == 0) return false;
        for (var i = 0; i < SlotCount; i++)
        {
            if (IdAt(i) != id) continue;
            Select(i);
            return true;
        }
        if (CountFor(id) <= 0 && !(creative && Add(id, autoEquip: false))) return false;
        if (CategoryOf(id) is InventoryCategory.Tools or InventoryCategory.Gear)
        {
            var instance = _tools.FirstOrDefault(t => t.DefinitionId == id);
            if (instance == null) return false;
            if (ToolInstanceAt(SelectedIndex) == instance.InstanceId) return true;
            EquipTool(SelectedIndex, instance.InstanceId);
            return true;
        }
        if (IdAt(SelectedIndex) == id) return true;
        EquipStackable(SelectedIndex, id);
        return true;
    }

    /// <summary>Pool total for a stackable id, or the live-instance count for a tool id.</summary>
    public int CountFor(ushort id)
    {
        var category = CategoryOf(id);
        return category switch
        {
            InventoryCategory.Blocks => _blocks.GetValueOrDefault(id),
            InventoryCategory.Misc => _misc.GetValueOrDefault(id),
            InventoryCategory.Tools or InventoryCategory.Gear => ToolsOf(id),
            _ => 0,
        };
    }

    // Every hotbar slot asks each frame, and a lambda over id would be allocated on every call, tool or not
    private int ToolsOf(ushort id)
    {
        var count = 0;
        foreach (var tool in _tools)
            if (tool.DefinitionId == id) count++;
        return count;
    }

    /// <summary>The crafting stations (a workbench) standing within reach of whoever crafts from this inventory, refreshed
    /// by its owner (<c>CraftingStations.Refresh</c>): each station's id, and a <c>StationUpgrade.Key</c> for every
    /// upgrade one of them carries itself. A recipe that names a station (and an upgrade) crafts only with its key here.
    /// Never saved or sent; each side scans its own world.</summary>
    public HashSet<int> NearStations { get; } = [];

    /// <summary>The tools on those stations that a craft naming their upgrade wears, refreshed with them.</summary>
    public NearStationTools NearTools { get; } = new();

    /// <summary>The way last picked for each item that can be made in several.</summary>
    public CraftChoices CraftChoices { get; } = new();

    /// <summary>
    /// The crafting list's craft, the player's own and the server's replay of it alike: <paramref name="batch"/> crafts of
    /// <paramref name="recipe"/>, each ingredient out of its item in <paramref name="members"/> only. When there was a
    /// choice of ways, or one was kept already, this one is kept (<see cref="CraftChoices"/>). False when the batch cannot
    /// be made, consuming nothing.
    /// </summary>
    public bool Craft(CraftingRecipe recipe, int batch, ushort[] members)
    {
        var choice = new CraftChoice(recipe, members);
        // Asked before the craft, which may use up what made it a choice
        var keep = CraftChoices.Of(recipe.ResultId) != null || CraftOptions.IsChoice(this, recipe.ResultId);
        if (!TryCraft(recipe, batch, choice.Pick)) return false;
        if (keep) CraftChoices.Keep(choice);
        return true;
    }

    /// <summary>Whether one craft of this recipe would succeed: ingredients on hand plus
    /// room for the result (consumption frees room first, so a full pool still crafts
    /// when the ingredients come out of it). Tag ingredients pool every member's stock.</summary>
    public bool CanCraft(CraftingRecipe recipe) => CanCraftBatch(recipe, 1, null);

    /// <summary>
    /// Whether <paramref name="batch"/> crafts would succeed. A null
    /// <paramref name="pickMember"/> pools every accepted id per ingredient; otherwise the
    /// picked member alone must cover its ingredient's share.
    /// </summary>
    public bool CanCraftBatch(CraftingRecipe recipe, int batch,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember) => InventoryCrafting.CanCraftBatch(this, recipe, batch, pickMember);

    /// <summary>Consumes one craft's ingredients and adds its result. Returns false when
    /// the recipe is not currently craftable, consuming nothing.</summary>
    public bool TryCraft(CraftingRecipe recipe) => TryCraft(recipe, 1, null);

    /// <summary>
    /// Consumes <paramref name="batch"/> crafts and adds their results. A null
    /// <paramref name="pickMember"/> spends tag ingredients greedily across members;
    /// otherwise each ingredient comes out of its picked member only. A recipe that names a station's upgrade wears the
    /// tool there by one use a craft, and a batch stops at the craft that breaks it. Returns false when
    /// the batch is not currently craftable, consuming nothing.
    /// </summary>
    public bool TryCraft(CraftingRecipe recipe, int batch,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        batch = Math.Min(batch, NearTools.UsesLeft(recipe));
        if (!InventoryCrafting.TryCraft(this, recipe, batch, pickMember)) return false;
        NearTools.Wear(recipe, batch);
        NoteCrafted(recipe.ResultId, recipe.ResultCount * batch);
        return true;
    }

    /// <summary>
    /// Raised with the result id and count after every craft this inventory made: the crafting list
    /// (<see cref="TryCraft(CraftingRecipe, int, Func{int, CraftingRecipe.Ingredient, ushort})"/>) and the
    /// anvil's forge (<see cref="NoteCrafted"/>). Only an inventory bound to a quest log is heard, so a
    /// client's predicted craft counts for nothing.
    /// </summary>
    public event Action<ushort, int>? Crafted;

    /// <summary>Reports a craft made outside the crafting list (an anvil forge) to <see cref="Crafted"/>.</summary>
    public void NoteCrafted(ushort resultId, int count) => Crafted?.Invoke(resultId, count);

    /// <summary>Display name for a list row or preview heading.</summary>
    public static string DisplayName(ushort id)
    {
        if (BlockType.ById[id] != null) return BlockType.ById[id]!.DisplayName;
        if (ItemRegistry.TryGet(id) is { } item) return item.Name;
        return $"unknown {id}";
    }

    /// <summary>Stackable rows of a storage pool, holding something only (name-sorted). The misc pool's rows include the
    /// stackable tools; what a tab lists is <see cref="InventoryTabs.Entries"/>.</summary>
    public IReadOnlyList<StackRow> StackEntries(InventoryCategory category)
    {
        if (category is InventoryCategory.Crafting or InventoryCategory.Tools or InventoryCategory.Gear)
            return [];
        var store = category == InventoryCategory.Blocks ? _blocks : _misc;
        // The panel's order: by display name, then the fuller stack first. Rows are always built
        // here, so the list is sorted by construction and a sort button would be a no-op.
        return store
            .Where(kv => kv.Value > 0)
            .OrderBy(kv => DisplayName(kv.Key), StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(kv => kv.Value)
            .Select(kv => new StackRow(kv.Key, DisplayName(kv.Key), kv.Value))
            .ToArray();
    }

    /// <summary>One row per tool instance (name-sorted, oldest first within a name).</summary>
    public IReadOnlyList<ToolRow> ToolEntries() => InstanceEntries(gear: false);

    /// <summary>One row per gear instance (name-sorted, oldest first within a name).</summary>
    public IReadOnlyList<ToolRow> GearEntries() => InstanceEntries(gear: true);

    private ToolRow[] InstanceEntries(bool gear) =>
        _tools
            .Where(t => (t.Item is GearItem) == gear)
            .OrderBy(t => DisplayName(t.DefinitionId), StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.InstanceId)
            .Select(t => new ToolRow(t.InstanceId, t.DefinitionId, DisplayName(t.DefinitionId)))
            .ToArray();

    /// <summary>Item id a tool instance currently is, or 0 when it is gone.</summary>
    public ushort ToolItemId(int instanceId) =>
        _tools.FirstOrDefault(t => t.InstanceId == instanceId)?.DefinitionId ?? 0;

    /// <summary>Live tool stack for an instance id, or null when it is gone. Used by the item
    /// use dispatcher to hand the override its per-instance state.</summary>
    public ItemStack? GetToolStack(int instanceId) => TryGetToolStack(instanceId, out var stack) ? stack : null;

    /// <summary>The live tool stack for an instance id, false when it is gone. Allocation-free (a plain
    /// loop), since the HUD reads the held staff's stack every frame.</summary>
    public bool TryGetToolStack(int instanceId, [NotNullWhen(true)] out ItemStack? stack)
    {
        stack = LiveTool(instanceId);
        return stack != null;
    }

    /// <summary>Durability left on a tool instance, or null when it has none / is gone.</summary>
    public int? ToolDurabilityLeft(int instanceId)
    {
        var stack = _tools.FirstOrDefault(t => t.InstanceId == instanceId);
        if (stack == null || !stack.UsesDurability) return null;
        return stack.Get<DurabilityComponent>().UsesLeft;
    }

    /// <summary>Durability fraction 0..1 for the bar, or null when endless / gone.</summary>
    public float? ToolDurabilityFraction(int instanceId)
    {
        var stack = _tools.FirstOrDefault(t => t.InstanceId == instanceId);
        if (stack == null || !stack.UsesDurability) return null;
        return stack.DurabilityFraction;
    }

    /// <summary>Spends durability on a tool instance, removing it when it breaks. Returns true when it broke.</summary>
    public bool DamageTool(int instanceId, int amount = 1)
    {
        var stack = _tools.FirstOrDefault(t => t.InstanceId == instanceId);
        if (stack == null) return false;
        if (!stack.UsesDurability) return false;
        if (!stack.Damage(amount)) return false;
        RemoveTool(instanceId);
        return true;
    }

    /// <summary>Whether a tool instance's use delay has elapsed at this scene time.</summary>
    public bool ToolReadyAt(int instanceId, double now)
    {
        var stack = _tools.FirstOrDefault(t => t.InstanceId == instanceId);
        return stack != null && stack.CanUseAt(now);
    }

    /// <summary>Starts a tool instance's use-delay cooldown at this scene time.</summary>
    public void MarkToolUsed(int instanceId, double now, float delay) =>
        _tools.FirstOrDefault(t => t.InstanceId == instanceId)?.MarkUsed(now, delay);

    /// <summary>
    /// Snapshots the whole inventory for <c>player.json</c>: every pool entry, every tool
    /// instance with its components, the hotbar layout and the selection. Content is named
    /// through <see cref="SaveNames"/>; an id with no stable name is left out with one warning.
    /// </summary>
    public PlayerSaveData.InventoryData Export() => InventorySaveCodec.Export(this);

    /// <summary>
    /// Whether this player has ever obtained the id — the look-at label's "Unknown" rule (see
    /// <see cref="LookLabel"/>). Every credited id is marked in <see cref="Add(ushort, int, bool)"/>, a block the
    /// player mined in <see cref="MarkKnown"/>, and a restored save's obtained names are marked on import.
    /// </summary>
    public bool Knows(ushort id) => _known.Contains(id);

    /// <summary>How many ids this player has ever obtained. The set only grows, so an unchanged count is an unchanged
    /// set, which a page listing them watches.</summary>
    public int KnownCount => _known.Count;

    /// <summary>
    /// Marks an id discovered without crediting it: the player mined that block (a break by a blast or any other
    /// non-player cause never calls this) or studied the thing with the Codex Arcana. A hot metal piece makes its cold form
    /// known too. False when it was already known.
    /// </summary>
    public bool MarkKnown(ushort id)
    {
        var isNew = _known.Add(id);
        _known.Add(HotMetals.ColdOf(id));
        return isNew;
    }

    /// <summary>The age this player has reached: that of the best metal they have ever made (<see cref="Item.Age"/>). It never goes
    /// back. Saved with the inventory and synced in its snapshot.</summary>
    public MaterialAge Age { get; internal set; }

    /// <summary>Raised when <see cref="NoteMade"/> reaches a new age.</summary>
    public event Action? AgeReached;

    /// <summary>This player made an item (crafted, forged, or took it cast or carburized out of a station): the first of a
    /// metal reaches its age. Only the authoritative side calls it; a find, a gift or a grant is not made.</summary>
    public void NoteMade(ushort id)
    {
        if (ItemRegistry.TryGet(id) is not { } item || item.Age <= Age) return;
        Age = item.Age;
        AgeReached?.Invoke();
    }

    /// <summary>
    /// Moves whenever the spell parts this inventory knows really change (never for an equal set), so
    /// a screen that lists them rebuilds only then.
    /// </summary>
    public int KnownPartsVersion { get; private set; }

    /// <summary>
    /// Whether this player has learned the spell part with key <paramref name="key"/>
    /// (<c>&lt;kind&gt;/&lt;name&gt;</c>). Read it through <see cref="Magic.KnownSpellParts.Knows"/>,
    /// the one known-part rule, which also lets creative know every part.
    /// </summary>
    public bool KnowsPart(string key) => _knownParts.Contains(key);

    /// <summary>The spell part keys this player has learned.</summary>
    public IReadOnlyCollection<string> KnownParts => _knownParts;

    /// <summary>
    /// Learns every key in <paramref name="keys"/> and returns whether any was new;
    /// <see cref="KnownPartsVersion"/> moves once when one was. Nothing in the game teaches
    /// a part anymore; a player knows the ones an older save holds.
    /// </summary>
    public bool LearnParts(IEnumerable<string> keys)
    {
        var learned = false;
        foreach (var key in keys)
            learned |= _knownParts.Add(key);
        if (learned) KnownPartsVersion++;
        return learned;
    }

    /// <summary>
    /// The player's study of the new magic: scanned things, learned aspects, discovered spells. Saved beside the inventory
    /// in <c>player.json</c> (<see cref="PlayerSaveData.Arcana"/>), not in <see cref="Export"/>, so the inventory snapshot
    /// a server sends is unchanged by it.
    /// </summary>
    public ArcanaStudy Arcana { get; } = new();

    /// <summary>
    /// Replaces the known spell parts with <paramref name="keys"/> (a save or a server snapshot). An
    /// equal set changes nothing, so a client importing every snapshot never rebuilds an open builder.
    /// </summary>
    internal void ReplaceKnownParts(IEnumerable<string> keys)
    {
        var next = new HashSet<string>(keys, StringComparer.Ordinal);
        if (next.SetEquals(_knownParts)) return;
        _knownParts.Clear();
        _knownParts.UnionWith(next);
        KnownPartsVersion++;
    }

    /// <summary>
    /// Replaces everything this inventory holds — the constructor's spawn stock included —
    /// with a saved one (main thread). Everything a player could have saved comes back even when it takes more room than
    /// a tab has now (it then takes no more until there is room; only an edited save's surplus is cut), tool instance ids
    /// are kept (a repeated id is restored once) and later pickups get ids above every restored one; a
    /// durability or crucible value is clamped to this run's maximum. Names this run does not
    /// know, or that belong to the wrong pool, are dropped with one warning, and a hotbar slot
    /// pointing at dropped content comes back empty. The known spell parts are replaced by the saved
    /// keys this run still has (an unknown key is named in the same warning; a save from before known
    /// parts knows none). The discovered waystones are replaced by the saved ones (none for a save from before them).
    /// </summary>
    public void Import(PlayerSaveData.InventoryData data) => InventorySaveCodec.Import(this, data);

    internal Dictionary<ushort, int>? StoreOf(ushort id) => CategoryOf(id) switch
    {
        InventoryCategory.Blocks => _blocks,
        InventoryCategory.Misc => _misc,
        _ => null,
    };

    internal void ClearSlotsShowing(ushort id)
    {
        for (var i = 0; i < _hotbar.Length; i++)
            if (_hotbar[i] is { IsTool: false } slot && slot.Id == id)
                _hotbar[i] = HotbarSlot.Empty;
        if (Offhand is { IsTool: false } offhand && offhand.Id == id)
            Offhand = HotbarSlot.Empty;
    }

    /// <summary>
    /// First hotbar slot showing nothing (empty or holding a long-gone tool), or -1 when
    /// the hotbar is full. New pickups equip there.
    /// </summary>
    private int FirstEmptySlot()
    {
        for (var i = 0; i < _hotbar.Length; i++)
            if (IdAt(i) == 0)
                return i;
        return -1;
    }

    private void EquipNewStackable(ushort id)
    {
        var slot = FirstEmptySlot();
        if (slot >= 0)
            EquipStackable(slot, id);
    }

    private void EquipNewTool(int instanceId)
    {
        // Lantern pickups prefer the current empty slot, but never switch the player's selection.
        var lantern = LanternState.IsLantern(GetToolStack(instanceId)!.DefinitionId);
        var slot = lantern && IdAt(SelectedIndex) == 0 ? SelectedIndex : FirstEmptySlot();
        if (slot >= 0)
            EquipTool(slot, instanceId);
    }

    private static int Wrap(int index) => ((index % SlotCount) + SlotCount) % SlotCount;

    /// <summary>A stockless pool that knows no spell part; a new survival player starts from it plus
    /// the starter kit.</summary>
    public static Inventory Empty() => new();

    private Inventory()
    {
        Equipment = new Equipment(this);
    }

    /// <summary>One stackable list row: icon, name and the pool count for that id.</summary>
    public readonly record struct StackRow(ushort Id, string Name, int Count);

    /// <summary>One tool list row: icon, name and the instance it equips.</summary>
    public readonly record struct ToolRow(int InstanceId, ushort ItemId, string Name);
}
