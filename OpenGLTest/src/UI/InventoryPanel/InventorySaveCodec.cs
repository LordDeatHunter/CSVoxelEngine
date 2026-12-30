using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Spells;
using VoxelEngine.Electricity;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.UI.Crafting;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// The save mapping of an <see cref="Inventory"/>: its pools, tool instances, hotbar and
/// selection to and from the <c>player.json</c> inventory shape. Static over the inventory
/// it is handed, whose pools it reads or refills in place; <see cref="Inventory.Export"/> and
/// <see cref="Inventory.Import"/> forward here.
/// </summary>
public static class InventorySaveCodec
{
    /// <summary>
    /// Every <see cref="ItemStack"/> component type the save codec accounts for. Durability,
    /// crucible contents, a staff's bound spells (by part key) and the rename are written by
    /// <see cref="Inventory.Export"/>;
    /// <see cref="CooldownComponent"/> is handled by deliberate omission, since it holds an
    /// absolute window-clock time that means nothing in another session (a restored stack
    /// starts ready). The coverage test fails when a stack grows a component type not listed
    /// here, so a new one cannot be silently left out of the save.
    /// </summary>
    internal static readonly Type[] HandledComponentTypes =
    [
        typeof(DurabilityComponent), typeof(CrucibleComponent), typeof(DisplayNameComponent),
        typeof(CooldownComponent), typeof(StaffComponent), typeof(ModifiersComponent), typeof(LanternComponent),
        typeof(RodBait), typeof(StaffCirclesComponent), typeof(OrbFillComponent), typeof(WaystoneScrollComponent),
        typeof(ChargeComponent), typeof(BarrelContents),
    ];

    /// <inheritdoc cref="Inventory.Export"/>
    internal static PlayerSaveData.InventoryData Export(Inventory inventory)
    {
        var unnamed = new List<string>();

        List<PlayerSaveData.StackData> ExportStore(Dictionary<ushort, int> store)
        {
            var list = new List<PlayerSaveData.StackData>();
            foreach (var (id, count) in store)
            {
                if (count <= 0) continue;
                if (SaveNames.NameOf(id) is { } name)
                    list.Add(new PlayerSaveData.StackData { Name = name, Count = count });
                else unnamed.Add($"id {id}");
            }
            return list;
        }

        var tools = new List<PlayerSaveData.ToolData>();
        foreach (var stack in inventory.Tools)
            if (ExportInstance(stack, unnamed) is { } tool)
                tools.Add(tool);

        var hotbar = new List<PlayerSaveData.HotbarSlotData>(Inventory.SlotCount);
        foreach (var slot in inventory.Hotbar)
            hotbar.Add(ExportSlot(slot));

        var data = new PlayerSaveData.InventoryData
        {
            Blocks = ExportStore(inventory.Blocks),
            Misc = ExportStore(inventory.Misc),
            Tools = tools,
            Hotbar = hotbar,
            Offhand = ExportSlot(inventory.Offhand),
            SelectedIndex = inventory.SelectedIndex,
            NextToolInstance = inventory.NextToolInstance,
            Known = ExportKnown(inventory),
            Age = inventory.Age.ToString(),
            // Always a list, empty or not: null is reserved for a save from before known parts
            KnownParts = inventory.KnownParts.OrderBy(k => k, StringComparer.Ordinal).ToList(),
            Equipped = inventory.Equipment.Slots.Any(s => s != 0) ? inventory.Equipment.Slots.ToList() : null,
            Waystones = inventory.Waystones.Entries
                .Select(e => new PlayerSaveData.DiscoveredWaystoneData { Cell = [e.X, e.Y, e.Z], Name = e.Name })
                .ToList(),
            TowerMarks = inventory.TowerMarks.ToColumns(),
            VolcanoMarks = inventory.VolcanoMarks.ToColumns(),
            PyramidMarks = inventory.PyramidMarks.ToColumns(),
            GardenMarks = inventory.GardenMarks.ToColumns(),
            DenMarks = inventory.DenMarks.ToColumns(),
            DungeonMarks = ExportDungeonMarks(inventory.DungeonMarks),
            Creatures = inventory.Creatures.Items.ToList(),
            CraftChoices = inventory.CraftChoices.All.Select(c => new PlayerSaveData.CraftChoiceData
            {
                Recipe = c.Recipe.Name, Members = c.Members.Select(SaveNames.NameOf).ToList(),
            }).ToList(),
        };
        if (unnamed.Count > 0)
            Log.Warn($"Player save: left out content with no save name: {string.Join(", ", unnamed)}");
        return data;
    }

    /// <summary>
    /// One tool or gear instance with every component it carries, by name (a chest slot, a saved tool). Null, with the
    /// reason noted in <paramref name="unnamed"/>, when its item has no stable save name.
    /// </summary>
    public static PlayerSaveData.ToolData? ExportInstance(ItemStack stack, List<string> unnamed)
    {
        if (SaveNames.NameOf(stack.DefinitionId) is not { } name)
        {
            unnamed.Add($"tool id {stack.DefinitionId}");
            return null;
        }
        var tool = new PlayerSaveData.ToolData { InstanceId = stack.InstanceId, Name = name };
        if (stack.UsesDurability)
        {
            var durability = stack.Get<DurabilityComponent>();
            tool.UsesLeft = durability.UsesLeft;
            tool.MaxUses = durability.MaxUses;
        }
        if (stack.Item.CrucibleCapacityMl > 0)
            tool.Crucible = CrucibleSaveCodec.Export(stack.Get<CrucibleComponent>());
        if (stack.Item is StaffItem staff && stack.Get<StaffComponent>() is var spells
            && ArcanaStackCodec.ExportCircles(stack.Get<StaffCirclesComponent>()) is var circles
            && (spells != default || circles != null))
        {
            var slots = new List<List<string>?>(staff.Slots);
            for (var i = 0; i < staff.Slots; i++)
                slots.Add(spells.IsBound(i) ? spells.PartsAt(i).ToList() : null);
            tool.Staff = new PlayerSaveData.StaffData { Slots = slots, Selected = spells.Selected, Circles = circles };
        }
        tool.Orb = ArcanaStackCodec.ExportFill(stack);
        if (stack.Has<WaystoneScrollComponent>() && stack.Get<WaystoneScrollComponent>() is var scroll)
            tool.Scroll = new PlayerSaveData.DiscoveredWaystoneData { Cell = [scroll.X, scroll.Y, scroll.Z], Name = scroll.Name };
        if (stack.Has<ModifiersComponent>())
            tool.Rolled = ExportRolled(stack.Get<ModifiersComponent>());
        if (LanternState.Of(stack) is { } lantern) tool.Lantern = LanternCodec.Export(lantern);
        if (stack.Has<ChargeComponent>()) tool.Charge = stack.Get<ChargeComponent>().Kilojoules;
        if (stack.Has<BarrelContents>()) tool.Barrel = BarrelSaveCodec.Export(stack.Get<BarrelContents>());
        if (RodBait.Of(stack) is { IsBaited: true } bait && SaveNames.NameOf(bait.BaitId) is { } baitName)
            tool.Bait = new PlayerSaveData.StackData { Name = baitName, Count = bait.Count };
        tool.CustomName = stack.Get<DisplayNameComponent>().CustomName;
        if (stack.Enchantments.Count > 0)
            tool.Enchantments = new Dictionary<string, int>(stack.Enchantments, StringComparer.Ordinal);
        return tool;
    }

    /// <summary>
    /// Rebuilds one instance from its saved form as instance <paramref name="instanceId"/>: the item must still exist
    /// and be tool-like (a Tools, Misc or Gear item, including lantern blocks), and every component is restored through the same
    /// rules a player save uses. Null, with the reason in <paramref name="dropped"/>, when it cannot be restored.
    /// </summary>
    internal static ItemStack? ImportInstance(int instanceId, PlayerSaveData.ToolData tool, List<string> dropped)
    {
        // Any pure item may be a tool instance, not just a Tools-category one: the spawn stock puts the
        // copper pickaxe and axe (no durability, no use action, so their StorageCategory is Misc) straight into the
        // instance list, and a save must bring them back. Lantern blocks also own instances.
        var lantern = ImportLantern(tool);
        if (!SaveNames.TryResolve(tool.Name, out var id)
            || ItemRegistry.TryGet(id) is not { } item
            || Inventory.CategoryOf(id) is not (InventoryCategory.Tools or InventoryCategory.Misc
                or InventoryCategory.Gear))
        {
            dropped.Add(tool.Name ?? "(no name)");
            return null;
        }

        var stack = new ItemStack(instanceId, item);
        if (lantern != null) stack.Set(new LanternComponent(lantern));
        if (BatteryCharges.ProfileOf(id) is { } battery && tool.Charge is { } charge)
            stack.Set(BatteryCharges.Fit(charge, battery));
        if (BlockType.ById[id] is { FilledFormOf: not 0 and var barrel } && tool.Barrel is { } inside)
            stack.Set(BarrelSaveCodec.Import(inside, BlockType.ById[barrel]!.Barrel!, dropped));
        if (item.MaxDurability > 0 && tool.UsesLeft is { } usesLeft)
            stack.Set(new DurabilityComponent(Math.Clamp(usesLeft, 0, item.MaxDurability),
                item.MaxDurability));
        if (item.CrucibleCapacityMl > 0 && tool.Crucible is { } crucible)
        {
            var contents = CrucibleSaveCodec.Import(crucible, item.CrucibleCapacityMl, dropped);
            stack.Set(contents);
            // A filled form saved with nothing in it is its empty container
            if (contents.IsEmpty && item.VesselEmptyFormId != 0 && ItemRegistry.TryGet(item.VesselEmptyFormId) is { } emptied)
                stack.SetItem(emptied);
        }
        if (item is StaffItem staffItem && tool.Staff is { } staffData)
        {
            RestoreStaff(stack, staffItem, staffData, tool.Name, dropped);
            ArcanaStackCodec.ImportCircles(stack, staffItem, staffData.Circles, tool.Name, dropped);
        }
        ArcanaStackCodec.ImportFill(stack, tool.Orb, dropped);
        if (item is WaystoneScrollItem && tool.Scroll is { } scroll)
        {
            // A scroll whose waystone cannot be read comes back empty
            if (scroll.Cell is { Length: 3 } cell && WaystoneNames.TrySanitize(scroll.Name, out var name))
                stack.Set(new WaystoneScrollComponent(cell[0], cell[1], cell[2], name));
            else dropped.Add($"waystone {scroll.Name ?? "(no name)"}");
        }
        if (item is GearItem && tool.Rolled is { } rolled)
            RestoreRolled(stack, rolled, tool.Name, dropped);
        if (item.Rod != null && tool.Bait is { Count: > 0 } bait)
        {
            // A bait whose item is gone, or that is no longer bait, comes off the hook
            if (SaveNames.TryResolve(bait.Name, out var baitId) && RodBait.ProfileOf(baitId) != null)
                stack.Set(new RodBait(baitId, bait.Count.Value));
            else dropped.Add(bait.Name ?? "(no name)");
        }
        if (tool.CustomName != null)
            stack.Rename(tool.CustomName);
        if (tool.Enchantments != null)
            foreach (var (enchantment, level) in tool.Enchantments)
                stack.Enchantments[enchantment] = level;
        return stack;
    }

    // Validate the component owner before a generic missing-item path could discard a complete lantern payload.
    private static LanternState? ImportLantern(PlayerSaveData.ToolData tool)
    {
        if (tool.Lantern == null) return null;
        if (!SaveNames.TryResolve(tool.Name, out var id) || !LanternState.IsLantern(id))
            throw new System.IO.InvalidDataException("Lantern metadata requires a known lantern item");
        return LanternCodec.Import(tool.Lantern);
    }

    // The obtained set as save names, for Export
    private static List<string> ExportKnown(Inventory inventory)
    {
        var names = new List<string>(inventory.Known.Count);
        foreach (var id in inventory.Known)
            if (SaveNames.NameOf(id) is { } name) names.Add(name);
        return names;
    }

    // Whatever the player holds was obtained, also in a save written before that was kept
    private static void MarkOwned(Inventory inventory)
    {
        inventory.Known.UnionWith(inventory.Blocks.Keys);
        inventory.Known.UnionWith(inventory.Misc.Keys);
        inventory.Known.UnionWith(inventory.Tools.Select(tool => tool.DefinitionId));
    }

    // A save from before the ages knows only what the player has had: the best metal among it is their age
    private static MaterialAge ImportAge(Inventory inventory, string? saved) =>
        Enum.TryParse<MaterialAge>(saved, out var age) && Enum.IsDefined(age)
            ? age
            : inventory.Known.Select(id => ItemRegistry.TryGet(id)?.Age ?? MaterialAge.Oak).DefaultIfEmpty().Max();

    /// <inheritdoc cref="Inventory.Import"/>
    internal static void Import(Inventory inventory, PlayerSaveData.InventoryData data)
    {
        if (data.Tools != null)
            foreach (var tool in data.Tools)
                if (tool != null) ImportLantern(tool);
        PreflightLegacyLanterns(data);
        inventory.Blocks.Clear();
        inventory.Misc.Clear();
        inventory.Tools.Clear();
        inventory.Known.Clear();
        Array.Fill(inventory.Hotbar, HotbarSlot.Empty);
        inventory.Offhand = HotbarSlot.Empty;
        var dropped = new List<string>();

        // The obtained set: the saved names that still exist this run
        if (data.Known != null)
            foreach (var name in data.Known)
                if (name != null && SaveNames.TryResolve(name, out var known)) inventory.Known.Add(known);

        // The known spell parts: the saved keys this run still has
        var knownParts = new List<string>();
        if (data.KnownParts != null)
            foreach (var key in data.KnownParts)
            {
                if (key == null) continue;
                if (SpellPartRegistry.TryGetByKey(key) != null) knownParts.Add(key);
                else dropped.Add($"spell part {key}");
            }
        inventory.ReplaceKnownParts(knownParts);

        inventory.Waystones.Replace(ImportWaystones(data.Waystones, dropped));
        inventory.TowerMarks.ReplaceColumns(data.TowerMarks);
        inventory.VolcanoMarks.ReplaceColumns(data.VolcanoMarks);
        inventory.PyramidMarks.ReplaceColumns(data.PyramidMarks);
        inventory.GardenMarks.ReplaceColumns(data.GardenMarks);
        inventory.DenMarks.ReplaceColumns(data.DenMarks);
        inventory.DungeonMarks.Replace(ImportDungeonMarks(data.DungeonMarks));
        inventory.Creatures.Replace((data.Creatures ?? []).Where(name => EntityRegistry.TryGet(name ?? "") != null));

        inventory.CraftChoices.Replace(ImportCraftChoices(data.CraftChoices));

        ImportStore(data.Blocks, InventoryCategory.Blocks, inventory.Blocks, dropped);
        ImportStore(data.Misc, InventoryCategory.Misc, inventory.Misc, dropped);
        ImportTools(inventory, data, dropped);
        MigrateLanterns(inventory, data.Blocks);
        MigrateStackedTools(inventory, data.Misc);
        inventory.Equipment.Restore(data.Equipped);
        MarkOwned(inventory);
        inventory.Age = ImportAge(inventory, data.Age);
        ImportHotbar(inventory, data);
        inventory.Select(data.SelectedIndex ?? 0);

        if (dropped.Count > 0)
            Log.Warn($"Player save: dropped inventory content this run cannot restore: {string.Join(", ", dropped)}");
    }

    // The kept ways to make an item. One whose recipe is gone or takes other items now is only forgotten: the list asks again
    private static IEnumerable<CraftChoice> ImportCraftChoices(List<PlayerSaveData.CraftChoiceData>? saved)
    {
        foreach (var data in saved ?? [])
        {
            if (data is not { Recipe: { } name, Members: { } names } || ContentRegistry.RecipeByName(name) is not { } recipe
                || names.Count != recipe.Ingredients.Length) continue;
            var members = names.Select(member => SaveNames.TryResolve(member, out var id) ? id : (ushort)0).ToArray();
            if (members.Where((id, i) => !recipe.Ingredients[i].Accepts(id)).Any()) continue;
            yield return new CraftChoice(recipe, members);
        }
    }

    // The discovered waystones: every entry with a cell and a name left after the rename rules (an edited file cannot
    // smuggle in a name a rename would refuse)
    /// <summary>Discovered dungeons in their saved shape (<c>player.json</c>, a group's share in <c>groups.json</c>).</summary>
    internal static List<PlayerSaveData.DungeonMarkData> ExportDungeonMarks(DungeonMarks marks) =>
        marks.Items.Select(m => new PlayerSaveData.DungeonMarkData { Dungeon = m.Dungeon, Column = [m.X, m.Z] }).ToList();

    /// <summary>Saved dungeon marks back, dropping an entry without a kind or a two-number column.</summary>
    internal static IEnumerable<DungeonMark> ImportDungeonMarks(List<PlayerSaveData.DungeonMarkData>? saved) =>
        (saved ?? []).Where(m => m is { Dungeon: { Length: > 0 }, Column.Length: 2 })
            .Select(m => new DungeonMark(m.Dungeon!, m.Column![0], m.Column[1]));

    private static List<DiscoveredWaystones.Entry> ImportWaystones(List<PlayerSaveData.DiscoveredWaystoneData>? saved,
        List<string> dropped)
    {
        var entries = new List<DiscoveredWaystones.Entry>();
        if (saved == null) return entries;
        foreach (var data in saved)
        {
            if (data?.Cell is not { Length: 3 } cell || !WaystoneNames.TrySanitize(data.Name, out var name))
            {
                dropped.Add($"waystone {data?.Name ?? "(no name)"}");
                continue;
            }
            entries.Add(new DiscoveredWaystones.Entry(cell[0], cell[1], cell[2], name));
        }
        return entries;
    }

    private static void ImportStore(List<PlayerSaveData.StackData>? entries,
        InventoryCategory category, Dictionary<ushort, int> store, List<string> dropped)
    {
        if (entries == null) return;
        // A save from before the tools had a room of their own may hold a whole pool of stacked pickaxes, and all of them
        // come back: each room's stacks are only held to the most the pool ever took, which bounds an edited file
        var most = Inventory.CapacityOf(category);
        var used = new Dictionary<InventoryCategory, int>();
        foreach (var entry in entries)
        {
            if (entry == null) continue;
            if (SaveNames.TryResolve(entry.Name, out var legacy) && (LanternState.IsLantern(legacy) || WasStacked(legacy))) continue;
            if (!SaveNames.TryResolve(entry.Name, out var id) || Inventory.CategoryOf(id) != category)
            {
                dropped.Add(entry.Name ?? "(no name)");
                continue;
            }
            var room = Inventory.RoomOf(id) ?? category;
            var count = Math.Min(entry.Count ?? 0, most - used.GetValueOrDefault(room));
            if (count <= 0) continue;
            store[id] = store.GetValueOrDefault(id) + count;
            used[room] = used.GetValueOrDefault(room) + count;
        }
    }

    // Old lanterns were block-pool counts. Preserve every bounded old unit.
    // Check all IDs against the same accepted-tool import rules before clearing the destination.
    private static void PreflightLegacyLanterns(PlayerSaveData.InventoryData data)
    {
        if (data.Blocks == null || !data.Blocks.Any(e => e != null
                && SaveNames.TryResolve(e.Name, out var id) && LanternState.IsLantern(id)
                && (e.Count ?? 0) > 0)) return;

        var restored = Inventory.Empty();
        ImportTools(restored, data, new List<string>());
        var available = restored.NextToolInstance == Inventory.ExhaustedInstanceId
            ? 0L : (long)int.MaxValue - restored.NextToolInstance + 1;
        foreach (var entry in data.Blocks)
        {
            if (entry == null || !SaveNames.TryResolve(entry.Name, out var id) || !LanternState.IsLantern(id))
                continue;
            var count = Math.Clamp(entry.Count ?? 0, 0, Inventory.BlockCapacity);
            if (count > available)
                throw new InvalidDataException("Legacy lantern migration needs more positive inventory instance IDs");
            available -= count;
        }
    }

    private static void MigrateLanterns(Inventory inventory, List<PlayerSaveData.StackData>? entries)
    {
        if (entries == null) return;
        foreach (var entry in entries)
            if (entry != null && SaveNames.TryResolve(entry.Name, out var id) && LanternState.IsLantern(id))
                for (var i = 0; i < Math.Clamp(entry.Count ?? 0, 0, Inventory.BlockCapacity); i++)
                    inventory.Tools.Add(new ItemStack(inventory.AllocateInstanceId(), id));
    }

    /// <summary>Whether <paramref name="id"/> is an item with durability, which an older save may hold as a plain stack
    /// from before it wore (the handsaw): each unit comes back as an unworn instance.</summary>
    internal static bool WasStacked(ushort id) =>
        ItemRegistry.TryGet(id) is { MaxDurability: > 0, StorageCategory: InventoryCategory.Tools };

    private static void MigrateStackedTools(Inventory inventory, List<PlayerSaveData.StackData>? entries)
    {
        if (entries == null) return;
        foreach (var entry in entries)
            if (entry != null && SaveNames.TryResolve(entry.Name, out var id) && WasStacked(id))
                for (var i = 0; i < Math.Clamp(entry.Count ?? 0, 0, Inventory.MiscCapacity); i++)
                    inventory.Tools.Add(new ItemStack(inventory.AllocateInstanceId(), id));
    }

    private static void ImportTools(Inventory inventory, PlayerSaveData.InventoryData data, List<string> dropped)
    {
        var maxRestored = 0;
        if (data.Tools != null)
            foreach (var tool in data.Tools)
            {
                if (tool == null) continue;
                if (!SaveNames.TryResolve(tool.Name, out var id) || ItemRegistry.TryGet(id) is not { } item)
                {
                    dropped.Add(tool.Name ?? "(no name)");
                    continue;
                }
                // Instances are held to their room by themselves, not together with its stacks: a save whose pickaxes
                // overfill the tools' room still brings its buckets back. This only bounds an edited file
                var room = item.TabCategory;
                if (!LanternState.IsLantern(id) && inventory.InstancesIn(room) >= Inventory.CapacityOf(room))
                {
                    dropped.Add($"{tool.Name} (no room)");
                    continue;
                }
                if (tool.InstanceId is not { } instanceId || instanceId <= 0
                    || inventory.Tools.Any(t => t.InstanceId == instanceId))
                {
                    dropped.Add($"{tool.Name} (instance {tool.InstanceId?.ToString() ?? "none"})");
                    continue;
                }

                var stack = ImportInstance(instanceId, tool, dropped);
                if (stack == null) continue;
                inventory.Tools.Add(stack);
                maxRestored = Math.Max(maxRestored, instanceId);
            }
        inventory.NextToolInstance = data.NextToolInstance == Inventory.ExhaustedInstanceId
            || maxRestored == int.MaxValue
            ? Inventory.ExhaustedInstanceId
            : Math.Max(Math.Max(data.NextToolInstance ?? 1, 1), maxRestored + 1);
    }

    private static PlayerSaveData.RolledData ExportRolled(ModifiersComponent rolled) => new()
    {
        Rarity = rolled.Rarity.ToString(),
        Modifiers = rolled.Modifiers.Select(m => new PlayerSaveData.RolledModifierData
            { Stat = m.Stat.ToString(), Value = m.Value }).ToList(),
    };

    // A saved roll is trusted no further than the rules allow: the rarity and every stat must still exist, and a
    // value is clamped to what a roll of that stat can reach, so an edited file cannot mint an absurd piece
    private static void RestoreRolled(ItemStack stack, PlayerSaveData.RolledData data, string? name, List<string> dropped)
    {
        if (!Rarities.TryParse(data.Rarity, out var rarity))
        {
            dropped.Add($"{name} rarity {data.Rarity}");
            return;
        }
        // A roll is held to what the rules allow now, so a piece rolled under looser rules (an old save) loads tame
        var slot = (stack.Item as GearItem)?.Info.Slot ?? GearSlot.Accessory;
        var mods = new List<GearModifier>();
        if (data.Modifiers != null)
            foreach (var entry in data.Modifiers)
            {
                if (entry == null || !GearStats.TryParse(entry.Stat, out var stat) || !float.IsFinite(entry.Value))
                {
                    dropped.Add($"{name} modifier {entry?.Stat}");
                    continue;
                }
                var max = GearRoller.MaxModifierValue(stat, slot);
                mods.Add(new GearModifier(stat, Math.Clamp(entry.Value, -max, max)));
            }
        stack.Set(new ModifiersComponent(rarity, mods.ToArray()));
    }

    // Re-binds each saved slot through the binding rules against this run's spell parts and the
    // staff's own tags, so a slot this run cannot bind (past the slot count, an unknown part, a
    // recipe now invalid) is dropped and named rather than restored as it was.
    private static void RestoreStaff(ItemStack stack, StaffItem staff, PlayerSaveData.StaffData data, string? name,
        List<string> dropped)
    {
        var spells = default(StaffComponent);
        if (data.Slots != null)
            for (var i = 0; i < data.Slots.Count; i++)
            {
                if (data.Slots[i] is not { Count: > 0 } keys) continue;
                if (i >= staff.Slots)
                {
                    dropped.Add($"{name} spell slot {i + 1}");
                    continue;
                }
                if (!SpellDesign.TryParse(keys, out var design, out var missing))
                {
                    dropped.Add($"spell part {missing}");
                    continue;
                }
                if (StaffBinding.TryBind(staff, spells, i, design, out var bound, out var verdict)) spells = bound;
                else dropped.Add($"{name} spell slot {i + 1} ({verdict})");
            }

        spells = StaffBinding.Select(staff, spells, data.Selected ?? 0);
        if (spells != default) stack.Set(spells);
    }

    private static PlayerSaveData.HotbarSlotData ExportSlot(HotbarSlot slot) => slot.IsTool
        ? new PlayerSaveData.HotbarSlotData { IsTool = true, ToolInstance = slot.ToolInstance }
        : new PlayerSaveData.HotbarSlotData { IsTool = false, Name = SaveNames.NameOf(slot.Id), ToolInstance = 0 };

    private static void ImportHotbar(Inventory inventory, PlayerSaveData.InventoryData data)
    {
        inventory.Offhand = ImportSlot(inventory, data.Offhand);
        if (data.Hotbar == null) return;
        for (var i = 0; i < Math.Min(Inventory.SlotCount, data.Hotbar.Count); i++)
            inventory.Hotbar[i] = ImportSlot(inventory, data.Hotbar[i]);
    }

    // The slot a saved reference restores to, or empty when what it named is gone
    private static HotbarSlot ImportSlot(Inventory inventory, PlayerSaveData.HotbarSlotData? slot)
    {
        if (slot == null) return HotbarSlot.Empty;
        if (slot.IsTool == true)
            return slot.ToolInstance is { } instance
                   && inventory.Tools.Any(t => t.InstanceId == instance)
                   && !inventory.Equipment.IsEquipped(instance)
                ? new HotbarSlot(true, 0, instance)
                : HotbarSlot.Empty;
        if (SaveNames.TryResolve(slot.Name, out var stackedId) && (LanternState.IsLantern(stackedId) || WasStacked(stackedId))
            && inventory.Tools.FirstOrDefault(t => t.DefinitionId == stackedId) is { } unstacked)
            return new HotbarSlot(true, 0, unstacked.InstanceId);
        if (SaveNames.TryResolve(slot.Name, out var id) && inventory.StoreOf(id) != null
            && inventory.CountFor(id) > 0)
            return new HotbarSlot(false, id, 0);
        return HotbarSlot.Empty;
    }
}
