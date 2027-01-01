using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.App.Navigation;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Quests;
using VoxelEngine.Content.Stations;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Map.Markers;
using VoxelEngine.Railway.Carts;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Waypoints;
using VoxelEngine.VisualTest;

namespace VoxelEngine.App;

/// <summary>
/// The app's <see cref="IScenarioUi"/>: a visual scenario drives the [E] panel, the spell builder, the waystone screen, the
/// anvil's recipe list and the quest book through
/// the same input components a player's keys and clicks reach, so what it films is what the game does.
/// Built by Program from its own components; main thread only.
/// </summary>
internal sealed class ScenarioUi(InventoryPanelInput panelInput, ArcanaInput arcanaInput, WaystoneInput waystoneInput,
    ForgeInput forgeInput, ChatInput chatInput, QuestBookInput questBook, MapInput map, SideConfigInput sideConfig,
    OrbTableInput orbTable, FishingInput fishing, BookInput book, CompassPanelInput compassPanel, StationToolsInput stationTools,
    ScenarioMenus menus)
    : IScenarioUi
{
    public void Menu(string page, bool sample, string? backdrop, string? tab, float? progress, CharacterPageStep? character) =>
        menus.Show(page, sample, backdrop, tab, progress, character);

    public void Map(string action, float factor, Vector2? point)
    {
        var world = RequirePlaying("map");
        switch (action)
        {
            case "open":
                map.Open(world);
                break;
            case "close":
                map.Close();
                break;
            case "zoom":
                map.ZoomAt(point, factor);
                break;
            case "pan":
                map.PanBy(point ?? Vector2.Zero);
                break;
            case "teleport":
                map.TeleportTo(world, point!.Value);
                break;
            case "center":
                map.Recenter();
                break;
            case "square" or "round":
                map.SetMinimapRound(action == "round");
                break;
            case "group":
                map.ToggleGroup();
                break;
        }
    }

    public void Waypoint(string action, string? text, int row, Vector2? point)
    {
        var world = RequirePlaying("waypoint");
        var view = map.View.Waypoints;
        var control = action switch
        {
            "show" => WaypointHitKind.Row,
            "share" => WaypointHitKind.Share,
            "edit" => WaypointHitKind.Edit,
            "delete" => WaypointHitKind.Delete,
            _ => WaypointHitKind.Outside,
        };
        if (control != WaypointHitKind.Outside && !map.Waypoints.PressRow(world, row, control))
            throw new InvalidOperationException($"waypoint row {row + 1} is not listed.");
        switch (action)
        {
            case "create":
                map.Waypoints.BeginCreate(world, point ?? map.CanvasCenter);
                break;
            case "name":
                view.Name.Set(text);
                break;
            case "color":
                view.Color = (byte)row;
                break;
            case "confirm":
                map.Waypoints.Confirm(world);
                break;
            case "back":
                map.Back();
                break;
            case "list":
                map.Waypoints.OpenList(world);
                break;
            case "search":
                view.Listing.SearchFocused = true;
                view.Listing.Search.Text.Set(text);
                break;
            case "take" when !map.Waypoints.TakeNewest(world):
                throw new InvalidOperationException("no waypoint was shared in the chat.");
        }
        // The list's per-frame refresh runs in GameplayInput, which a scenario bypasses
        map.Waypoints.Update(world);
    }

    public void Compass(string action, string? kind)
    {
        var world = RequirePlaying("compass");
        switch (action)
        {
            case "open":
                if (!CompassPanelInput.HoldsCompass(world))
                    throw new InvalidOperationException("opening the compass panel needs a compass in hand (give and select one first).");
                compassPanel.Open(world);
                break;
            case "toggle":
                if (!CompassKinds.All().Any(k => k.Key == kind))
                    throw new InvalidOperationException($"'{kind}' is no kind of compass icon ({string.Join(", ", CompassKinds.All().Select(k => k.Key))}).");
                GameSettings.ToggleCompassKind(kind!);
                break;
            case "close":
                compassPanel.Close();
                break;
        }
    }

    public void Quests(string action, string? quest, float factor, Vector2? point)
    {
        var world = RequirePlaying("quests");
        var log = world.LocalPlayer.Quests;
        QuestType Named() => quest != null && log.Book.TryGet(quest, out var found)
            ? found
            : throw new InvalidOperationException($"no quest named '{quest}'.");
        switch (action)
        {
            case "open":
                questBook.Open(world);
                break;
            case "close":
                questBook.Close();
                break;
            case "select":
                var selected = Named();
                if (!log.IsVisible(selected))
                    throw new InvalidOperationException($"quest '{quest}' is still locked, so the book does not show it.");
                questBook.Open(world);
                questBook.GoTo(selected);
                break;
            case "click":
                var node = Named();
                if (!questBook.IsOpen || !log.IsVisible(node) || node.PlaceOn(questBook.View.Page) == null)
                    throw new InvalidOperationException($"quest '{quest}' has no node on the open page.");
                questBook.Click(node);
                break;
            case "page":
                questBook.Open(world);
                questBook.ShowPage(log.Book.PageIndex(quest)
                                   ?? throw new InvalidOperationException($"no quest page named '{quest}'."));
                break;
            case "complete":
                if (!log.ForceComplete(Named()))
                    throw new InvalidOperationException($"quest '{quest}' is locked or already complete.");
                break;
            case "earn":
                // The creative Shift+click: the quest and every quest it depends on, each a real completion
                log.ForceEarn(Named());
                break;
            case "equip":
                // The details panel's EQUIP: the quest's requirements ride under the minimap
                var equipped = Named();
                if (!QuestTracker.CanEquip(log, equipped))
                    throw new InvalidOperationException($"quest '{quest}' cannot be equipped (locked or complete).");
                if (!QuestTracker.IsEquipped(world.LocalPlayer.QuestView, equipped))
                    QuestTracker.Toggle(log, world.LocalPlayer.QuestView, equipped);
                break;
            case "zoom":
                questBook.ZoomAt(point, factor);
                break;
            case "pan":
                questBook.PanBy(point ?? Vector2.Zero);
                break;
        }
    }

    public void Chat(string action, string? text)
    {
        RequirePlaying("chat");
        chatInput.Scripted(action, text);
    }

    public void SetPanelOpen(bool open)
    {
        RequirePlaying("panel");
        panelInput.SetInventoryOpen(open);
    }

    public void OpenCraftingPage()
    {
        RequirePlaying("place");
        panelInput.OpenCraftingPage();
    }

    public void SelectTab(string tab)
    {
        RequirePlaying("tab");
        if (!Enum.TryParse<InventoryCategory>(tab, ignoreCase: true, out var category))
            throw new InvalidOperationException($"'{tab}' is not an inventory tab.");
        panelInput.SelectTab(category);
    }

    public void TypeSearch(string text, bool clear)
    {
        RequirePlaying("search");
        panelInput.TypeSearch(text, clear);
    }

    public void PickRow(int row)
    {
        RequirePlaying("row");
        panelInput.PickRow(row);
    }

    public void SetPointer(Vector2? canvasPoint)
    {
        panelInput.ScriptedPointer = canvasPoint;
        // A scenario frame runs no map input, so the open map's pointer is the scripted one (a place's label shows under it)
        map.View.Hover = canvasPoint;
    }

    public void SetCircleOpen(bool open, int? slot)
    {
        var world = RequirePlaying("circle");
        if (open && !HeldStaff.TryGet(world.Inventory, out _, out _))
            throw new InvalidOperationException("opening the circle screen needs a staff in hand (give one first).");
        arcanaInput.SetOpen(open);
        if (open && slot is { } shown && !arcanaInput.SelectSlot(world, shown))
            throw new InvalidOperationException($"the held staff has no slot {shown + 1}.");
    }

    public void LearnAspect(string aspect)
    {
        var world = RequirePlaying("learn");
        if (ArcanaRegistry.Catalog.TryGet(aspect) is not { } found)
            throw new InvalidOperationException($"'{aspect}' is no aspect.");
        var study = world.Inventory.Arcana.Export();
        study.Learned.Add(ArcanaKeys.AspectKey(found, 1));
        world.Inventory.Arcana.Import(study);
        world.Scans.SizeMana(world.LocalPlayer.LocalContext());
    }

    public void PlaceOrb(string aspect, int? place)
    {
        var world = RequirePlaying("orb");
        if (!arcanaInput.PlaceOrb(world, aspect, place))
            throw new InvalidOperationException(
                $"the circle screen refused an orb of '{aspect}' (not open, no such aspect, not learned, or a closed or full place).");
    }

    public void BindSpell()
    {
        var world = RequirePlaying("bind");
        if (!arcanaInput.Bind(world))
            throw new InvalidOperationException("the circle screen refused the bind (see the note's missing lines).");
    }

    public void OpenChest(int x, int y, int z)
    {
        var world = RequirePlaying("chest");
        panelInput.Chest.Open(world, new Vector3(x, y, z));
        // A locked chest refusing a keyless player is an answer too (its toast and rattle show it), as a barred one's is,
        // not a bad step
        if (!panelInput.Chest.IsOpen && !world.GetChunkManager().IsChestBarred(x, y, z)
            && !ChestAccess.IsLocked(world.Stations.Chests, world.GetChunkManager(), x, y, z, out _))
            throw new InvalidOperationException($"({x}, {y}, {z}) is not a chest in reach.");
    }

    public void OpenCartChest()
    {
        var world = RequirePlaying("chest cart");
        var eye = world.Camera.Position;
        var cart = world.Railway.Carts.Carts.Where(c => c.Kind == CartKind.Chest)
            .MinBy(c => Vector3.DistanceSquared(c.Position, eye));
        if (cart != null) panelInput.Chest.OpenCart(world, cart.Id);
        if (!panelInput.Chest.IsOpen) throw new InvalidOperationException("no chest cart in reach opened.");
    }

    public void OpenMountChests()
    {
        var world = RequirePlaying("mount chests");
        var eye = world.Camera.Position;
        var carrier = world.Populations.Wildlife.Where(a => a.Bond is { CarriesChests: true }).MinBy(a => Vector3.DistanceSquared(a.Position, eye));
        if (carrier != null) panelInput.Chest.OpenMount(world, carrier.Bond!.ChestId);
        if (!panelInput.Chest.IsOpen) throw new InvalidOperationException("no mount's chests in reach opened.");
    }

    public void OpenLantern()
    {
        var world = RequirePlaying("lantern");
        if (!world.RightClick.TryUseSelected(World.InteractionReach, out var outcome) || outcome != RightClickOutcome.Lantern)
            throw new InvalidOperationException("The click did not open a lantern.");
        panelInput.Chest.OpenLantern(world, world.RightClick.Lantern.Instance, world.RightClick.Lantern.Cell);
    }

    public void CloseChest() => panelInput.Chest.Close();

    public void PickChestRow(int row, bool all)
    {
        var world = RequirePlaying("chestrow");
        var view = world.ChestPanel;
        var rows = view.Rows();
        if (!view.IsOpen || row < 0 || row >= rows.Count)
            throw new InvalidOperationException($"Chest row {row + 1} is not listed ({rows.Count} rows).");
        panelInput.Chest.Withdraw(world, rows[row], all ? 0 : 1);
    }

    public void PanelInput(string action, string? hold, int slot)
    {
        RequirePlaying("panelinput");
        if (panelInput.PointerCanvas() == null || panelInput.PointerWindow() is not { } pointer)
            throw new InvalidOperationException("panelinput needs the [E] panel open and a hover step first.");
        if (action == "key")
        {
            panelInput.AssignHoveredRow(slot);
            return;
        }
        if (action == "rightclick")
        {
            panelInput.HandleInventoryRightClick(pointer);
            return;
        }
        if (action == "delete")
        {
            panelInput.HandleInventoryKey(Silk.NET.Input.Key.Delete);
            return;
        }
        if (action is "press" or "click") panelInput.RowDrag.Press(pointer);
        if (action == "press") return;
        panelInput.RowDrag.Track();
        panelInput.ScriptedShare = StackShares.Of(shift: hold == "shift", ctrl: hold == "ctrl");
        if (!panelInput.RowDrag.TryDrop(pointer)) panelInput.HandleInventoryClick(pointer);
        panelInput.ScriptedShare = null;
    }

    public void Amount(string action, int row, string? text)
    {
        var world = RequirePlaying("amount");
        // The popup opens beside the pointer, as a player's does: a scenario holds it with a hover step first
        var anchor = panelInput.ScriptedPointer ?? Vector2.Zero;
        var amount = panelInput.Amount;
        switch (action)
        {
            case "take":
            {
                var rows = world.ChestPanel.Rows();
                if (!world.ChestPanel.IsOpen || row < 0 || row >= rows.Count)
                    throw new InvalidOperationException($"Chest row {row + 1} is not listed ({rows.Count} rows).");
                panelInput.Chest.AskTake(world, rows[row], anchor);
                break;
            }
            case "deposit":
                panelInput.Chest.AskDeposit(panelInput.ListedRow(row).Id, anchor);
                break;
            case "throw":
                panelInput.RowDrag.ThrowItem(world, panelInput.ListedRow(row), 1, anchor);
                break;
            case "type":
                foreach (var c in text ?? "") amount.Type(c);
                break;
            case "wheel":
                amount.HandleScroll(row, shift: false);
                break;
            case "press":
                amount.Press(text switch
                {
                    "one" => AmountMenuHit.One,
                    "half" => AmountMenuHit.Half,
                    "all" => AmountMenuHit.All,
                    "cancel" => AmountMenuHit.Cancel,
                    "confirm" => AmountMenuHit.Confirm,
                    _ => throw new InvalidOperationException($"The amount popup has no button '{text}'."),
                });
                break;
            default:
                throw new InvalidOperationException($"Unknown amount action '{action}'.");
        }
        if (action is "take" or "deposit" or "throw" && !amount.IsOpen)
            throw new InvalidOperationException($"The {action} did not open the amount popup (a single unit moves at once).");
    }

    public void Waystone(string action, Vector3? cell, string? text, int row)
    {
        var world = RequirePlaying("waystone");
        switch (action)
        {
            case "open":
                waystoneInput.OpenFromStation(world, cell!.Value);
                if (!waystoneInput.IsOpen)
                    throw new InvalidOperationException($"{cell} is not a waystone in reach.");
                break;
            case "confirm":
                waystoneInput.Confirm();
                break;
            case "rename":
                if (!waystoneInput.BeginRename())
                    throw new InvalidOperationException("RENAME is only offered on the discovery popup and the list, to the first discoverer.");
                break;
            case "type":
                waystoneInput.TypeText(text ?? "");
                break;
            case "submit":
                waystoneInput.SubmitRename();
                break;
            case "back":
                waystoneInput.Back();
                break;
            case "close":
                waystoneInput.Close();
                break;
            case "teleport":
                if (!waystoneInput.TeleportToRow(row))
                    throw new InvalidOperationException($"Waystone row {row + 1} is not listed.");
                break;
        }
        // The input's per-frame refresh (rows, footer, reach) runs in GameplayInput, which a scenario bypasses
        waystoneInput.Update(world);
    }

    // The port a sideconfig step names on side face: the side's own without a name, -1 for auto, else the station's port
    // of that name
    private int PortIndex(int face, string? port)
    {
        if (port == null) return sideConfig.View.Ports[face];
        if (port.Equals("auto", StringComparison.OrdinalIgnoreCase)) return SideRoles.AutoPort;
        var names = sideConfig.View.PortNames[face]
                    ?? throw new InvalidOperationException($"side {face} of the pipe faces no station.");
        var index = Array.FindIndex(names, n => n.Equals(port, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index
            : throw new InvalidOperationException($"the station has no port {port} (it has {string.Join(", ", names)}).");
    }

    public void SideConfig(string action, Vector3? cell, int face, string? role, bool linked, string? port)
    {
        var world = RequirePlaying("sideconfig");
        switch (action)
        {
            case "open":
                if (!SideConfigInteraction.MayConfigure(world.Inventory.HeldItem, world.GetChunkManager(), cell!.Value.BlockCell()))
                    throw new InvalidOperationException("opening a side configuration needs a wrench in hand (give one first).");
                sideConfig.Open(world, cell!.Value);
                if (!sideConfig.IsOpen)
                    throw new InvalidOperationException($"{cell} is no pipe, stamp mill or sawmill in reach.");
                break;
            case "set":
                sideConfig.Set(world, face, role switch
                {
                    "pull" => SideRole.Input,
                    "push" => SideRole.Output,
                    "both" => SideRole.Both,
                    _ => SideRole.Disabled,
                }, linked, PortIndex(face, port));
                break;
            case "recipes":
                sideConfig.ShowRecipes(linked);
                break;
            case "pick":
            {
                var kind = MachineManager.KindAt(world.GetChunkManager(), sideConfig.View.Cell);
                var pick = MachineRecipes.IndexOf(kind, role);
                if (pick == MachineRecipes.Auto && role != "auto")
                    throw new InvalidOperationException($"the machine has no recipe named {role}.");
                sideConfig.Pick(world, pick);
                break;
            }
            case "close":
                sideConfig.Close();
                break;
        }
        // The input's per-frame check (the wrench, the reach) runs in GameplayInput, which a scenario bypasses
        sideConfig.Update(world);
    }

    public void StationTools(string action, Vector3? cell, int slot)
    {
        var world = RequirePlaying("stationtools");
        if (action == "open") stationTools.Open(world, cell!.Value.BlockCell());
        if (!stationTools.IsOpen)
            throw new InvalidOperationException(action == "open" ? $"{cell} is no station with tools in reach." : "no station's tools are open.");
        var slots = stationTools.View.Slots.Count;
        if (slot >= slots) throw new InvalidOperationException($"the station has {slots} tool slots.");
        switch (action)
        {
            case "take":
                stationTools.Take(world, slot);
                break;
            case "hover":
                stationTools.Hover(slot);
                break;
            case "close":
                stationTools.Close();
                break;
        }
    }

    public void OrbTable(string action, Vector3? cell, string? name, int count)
    {
        var world = RequirePlaying("orbtable");
        if (action == "open") orbTable.Open(world, cell!.Value);
        if (!orbTable.IsOpen)
            throw new InvalidOperationException(action == "open" ? $"{cell} is no orb table in reach." : "no orb table's screen is open.");
        var view = orbTable.View;
        switch (action)
        {
            case "pick":
                var aspect = name == null ? null
                    : ArcanaRegistry.TryGet(name) ?? throw new InvalidOperationException($"there is no aspect {name}.");
                orbTable.Do(world, OrbTableMove.Pick(aspect));
                break;
            case "infuse":
                if (!view.InfuseReady) throw new InvalidOperationException($"the table cannot infuse: {view.Status}");
                orbTable.Do(world, OrbTableMove.Infuse(count != 0));
                break;
            case "put":
                if (view.Carried.Count == 0) throw new InvalidOperationException("no orb the table fills is carried.");
                var carried = view.Carried[0];
                orbTable.Do(world, carried.InstanceId != 0
                    ? OrbTableMove.PutPartial(carried.InstanceId)
                    : OrbTableMove.PutEmpties(carried.Id, count));
                break;
            case "take":
                orbTable.Do(world, name switch
                {
                    "partial" => OrbTableMove.TakePartial(),
                    "filled" when view.Filled.Count > 0 => OrbTableMove.TakeFilled(view.Filled[0].Id, count),
                    "empties" => OrbTableMove.TakeEmpties(count),
                    _ => throw new InvalidOperationException("no filled orb waits on the table."),
                });
                break;
            case "ask":
                orbTable.Amount.Open(AmountPurpose.Take, view.Empties, panelInput.ScriptedPointer ?? Vector2.Zero);
                break;
            case "close":
                orbTable.Close();
                break;
        }
    }

    public void Forge(string action, Vector3? cell, int card)
    {
        var world = RequirePlaying("forge");
        switch (action)
        {
            case "open":
                if (!Mining.IsStationTool(world.Inventory.HeldItem, StationAt(world, cell!.Value)))
                    throw new InvalidOperationException("opening a work station's recipes needs its tool in hand (give and select one first).");
                forgeInput.Open(world, cell!.Value);
                break;
            case "metals":
                forgeInput.OpenMetals(world, cell!.Value);
                break;
            case "pick":
                if (!forgeInput.Pick(card))
                    throw new InvalidOperationException($"Forge card {card + 1} is not listed ({forgeInput.View.CardCount} cards).");
                break;
            case "close":
                forgeInput.Close();
                break;
        }
        // The input's per-frame check (the stack, the tool, the reach) runs in GameplayInput, which a scenario bypasses
        forgeInput.Update(world);
        if (action == "open" && !forgeInput.IsOpen)
            throw new InvalidOperationException($"{cell} is not a work station with a stack in reach.");
        if (action == "metals" && !forgeInput.IsOpen)
            throw new InvalidOperationException($"{cell} is not a smeltery in reach (the metal list needs an empty hand).");
    }

    public void Fish(string action, string? item)
    {
        var world = RequirePlaying("fish");
        if (!FishingInput.HoldsRod(world))
            throw new InvalidOperationException("the bait menu needs a fishing rod in hand (give and select one first).");
        if (action == "menu")
        {
            fishing.OpenMenu(world);
            return;
        }
        if (ItemRegistry.FindByFileName(item!) is not { Bait: not null } bait)
            throw new InvalidOperationException($"'{item}' is no bait item.");
        if (!fishing.PickBait(world, bait.Id))
            throw new InvalidOperationException($"'{item}' could not go on the hook (none in the pack?).");
    }

    public void Site(string action, string? block)
    {
        var world = RequirePlaying("site");
        if (action == "show")
        {
            world.SiteGhost.Show(ContentRegistry.SiteRecipeFor(ContentRegistry.Require(block!))
                                 ?? throw new InvalidOperationException($"'{block}' is not built in the world."));
            book.Update(world, rightHeld: false);
            return;
        }
        var before = world.Stations.Sites.All.Count;
        book.Update(world, rightHeld: true);
        book.Update(world, rightHeld: false);
        if (world.Stations.Sites.All.Count == before) throw new InvalidOperationException("no building site could be set down where the player looks.");
    }

    public void Book(string action, string? section, string? text, int row)
    {
        var world = RequirePlaying("book");
        if (!BookInput.HoldsBook(world))
            throw new InvalidOperationException("a book must be in hand (give and select item/field_guide or item/codex_arcana first).");
        switch (action)
        {
            case "hold" or "release":
                // The input's per-frame pass runs in GameplayInput, which a scenario bypasses
                book.Update(world, rightHeld: action == "hold");
                return;
            case "menu":
                book.OpenMenu(world, Enum.Parse<BookMenuTab>(text!, ignoreCase: true));
                break;
            case "close":
                book.CloseMenu();
                return;
            case "aspect":
                book.Menu.Aspect = ArcanaRegistry.Catalog.TryGet(text!)?.Id
                                   ?? throw new InvalidOperationException($"'{text}' is no aspect.");
                break;
            case "study":
                // A creature is studied outright: holding the book on one that moves is not what is filmed
                if (text!.StartsWith(ArcanaThings.MobPrefix, StringComparison.Ordinal))
                    world.Inventory.Arcana.Scan(text);
                else if (!book.StudyItem(world, ContentRegistry.Require(text)))
                    throw new InvalidOperationException($"'{text}' could not be studied (not in the pack?).");
                break;
            case "discover":
                if (!SpellCircle.TryParse(text, out var circle) || !CircleCompiler.TryCompile(circle, out var reading, out _))
                    throw new InvalidOperationException($"'{text}' is no spell circle.");
                world.Inventory.Arcana.Discover(reading);
                break;
            case "rename":
                if (!book.BeginRename(world, row - 1))
                    throw new InvalidOperationException($"the spells page lists no row {row}.");
                book.Menu.RenameField.Clear();
                book.TypeText(text!);
                book.SubmitRename(world);
                break;
            case "guide":
                book.OpenMenu(world, BookMenuTab.Guide);
                if (!book.TurnGuide(world, Enum.Parse<GuideSection>(section!, ignoreCase: true), text))
                    throw new InvalidOperationException($"the guide's {section} do not list '{text}' (not obtained or hit yet?).");
                break;
            case "search":
                (book.Menu.Tab == BookMenuTab.Study ? book.Menu.Search : book.Menu.Guide.Search).Set(text);
                break;
            case "layer":
                book.Menu.Guide.ShowLayer(row - 1);
                break;
            case "turn":
                book.Menu.Guide.DragPlan(new Vector2(row, 0f));
                break;
            case "notes":
                book.Menu.Guide.ShowsNotes = !book.Menu.Guide.ShowsNotes;
                break;
            case "show":
                book.PressShow(world);
                break;
            case "fix":
                book.Update(world, rightHeld: true);
                if (!world.Ghost.IsFixed) throw new InvalidOperationException("no structure's corner could be fixed (nothing shown, or no block in reach?).");
                break;
            case "meet":
                world.Inventory.Creatures.Add(EntityRegistry.Require(text!).Name);
                break;
        }
        book.Update(world, rightHeld: false);
    }

    // The work station profile of the block at the cell, null when it is none
    private static WorkStationProfile? StationAt(World world, Vector3 cell) =>
        world.GetChunkManager().TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _)
            ? BlockType.ById[id]?.WorkStation
            : null;

    private static World RequirePlaying(string what) =>
        Program.ActiveWorld is { IsPlaying: true } world
            ? world
            : throw new InvalidOperationException($"the world is not playing yet; wait before a {what} step.");
}
