using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Railway;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Chest;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The chest panel's input: opening a chest from a right-click (the [E] inventory list opens beside it), the clicks and
/// wheel over the chest card, deposits from the inventory list and the close. In singleplayer a move is applied to the
/// live chest at once; connected, it is sent to the server (<see cref="ClientSession.SendChestMove"/>) and the panel shows
/// the contents the server answers. Owned by <see cref="InventoryPanelInput"/>; main thread only.
/// </summary>
internal sealed class ChestInput
{
    private readonly RenderManager renderManager;
    private readonly InventoryView inventoryView;
    private readonly ClientSession session;
    private readonly InventoryPanelInput panel;
    private readonly TextFieldKeys textKeys;

    internal ChestInput(InputManager inputManager, RenderManager renderManager, InventoryView inventoryView,
        ClientSession session, InventoryPanelInput panel)
    {
        this.renderManager = renderManager;
        this.inventoryView = inventoryView;
        this.session = session;
        this.panel = panel;
        textKeys = new TextFieldKeys(inputManager);
    }

    private static World? ActiveWorld => Program.ActiveWorld;

    private bool Connected => session.Client != null;

    /// <summary>Whether a chest panel is up.</summary>
    internal bool IsOpen => ActiveWorld?.ChestPanel.IsOpen == true;

    /// <summary>
    /// Opens the chest at <paramref name="cell"/> for the local player: the [E] list opens beside it and, in
    /// singleplayer, the contents appear at once (a ruin chest rolling its loot); connected, the panel waits for the
    /// server's answer. A chest that is barred (<c>ChunkManager.IsChestBarred</c>, what a server refuses it by) or
    /// locked only rattles and says why.
    /// </summary>
    internal void Open(World world, Vector3 cell)
    {
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        var chunks = world.GetChunkManager();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id] is not { Chest: not null } type) return;

        if (chunks.IsChestBarred(x, y, z))
        {
            ChestTargets.Refuse(world, (x, y, z), ChestAccess.BarredMessage);
            return;
        }

        ChestState? contents = null;
        if (!Connected)
        {
            var locked = ChestAccess.IsLocked(world.Stations.Chests, chunks, x, y, z, out var key);
            contents = ChestAccess.TryOpen(world.Stations.Chests, chunks, world.Camera.Position, x, y, z, World.InteractionReach,
                world.Inventory);
            if (contents == null)
            {
                if (locked) ChestTargets.Refuse(world, (x, y, z), ChestAccess.LockedMessage(key));
                return;
            }
            world.Landmarks.OnChestOpened((x, y, z));
        }
        Show(world, ChestTarget.AtCell(x, y, z), type.DisplayName, contents);
    }

    /// <summary>Opens the chest cart <paramref name="cartId"/> for the local player in the same panel: in singleplayer
    /// when the railway lets this player reach it, connected once the server answers.</summary>
    internal void OpenCart(World world, int cartId)
    {
        var target = ChestTarget.OfCart(cartId);
        ChestState? contents = null;
        if (!Connected && (contents = ChestTargets.TryOpen(world, target, world.Camera.Position, world.Inventory)) == null)
            return;
        Show(world, target, ChestCartTitle, contents);
    }

    private const string ChestCartTitle = "Chest Minecart";

    /// <summary>Opens the chests <paramref name="chestId"/> a tamed mount carries (<see cref="TameBond.ChestId"/>) for the
    /// local player in the same panel: in singleplayer when it is in reach, connected once the server answers.</summary>
    internal void OpenMount(World world, int chestId)
    {
        if (MountChests.Find(world.Populations.Wildlife, chestId) is not { } mount) return;
        var target = ChestTarget.OfMount(chestId);
        ChestState? contents = null;
        if (!Connected && (contents = ChestTargets.TryOpen(world, target, world.Camera.Position, world.Inventory)) == null)
            return;
        Show(world, target, $"{mount.LabelName}'s Chests", contents);
    }

    private void Show(World world, ChestTarget target, string title, ChestState? contents)
    {
        panel.SetInventoryOpen(true);
        world.ChestPanel.Show(target, title, contents);
        if (Connected)
            session.SendChestOpen(target);
    }

    internal void OpenLantern(World world, int instance, Vector3 cell)
    {
        var target = cell.BlockCell();
        var fuel = Connected ? null : world.Stations.Lanterns.Resolve(world.LocalPlayer.LocalContext(), world.GetChunkManager(), instance, target);
        if (!Connected && fuel == null) return;
        panel.SetInventoryOpen(true);
        world.ChestPanel.ShowLantern(target, instance, fuel);
        if (Connected) session.SendLanternOpen(instance, target);
    }

    /// <summary>Closes the chest panel (the [E] list stays up) and tells the server when connected.</summary>
    internal void Close()
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return;
        world.ChestPanel.Close();
        if (inventoryView.Focus == InventoryFocus.ChestSearch)
            inventoryView.Focus = InventoryFocus.None;
        if (Connected)
            session.SendChestClose();
    }

    /// <summary>Once a frame: a chest that is gone, or out of the player's reach, closes (singleplayer judges it here; a
    /// server judges its own and answers with the closed answer).</summary>
    internal void Update(World world)
    {
        var view = world.ChestPanel;
        if (!view.IsOpen) return;
        if (view.LanternInstance is { } instance)
        {
            var fuel = world.Stations.Lanterns.Resolve(world.LocalPlayer.LocalContext(), world.GetChunkManager(), instance, view.Cell);
            if (fuel == null) { if (!Connected || instance > 0) Close(); }
            else if (!Connected) view.SetLantern(fuel);
            return;
        }
        if (Connected)
        {
            // A client holds no chest state: it closes on its own only what it sees leave reach (a chest block, or the
            // cart or mount its mirror draws) and the server's closed answer covers the rest
            var target = view.Target;
            var outOfReach = target.IsMount
                ? MountChests.Find(world.Populations.Wildlife, target.MountId) is not { } mount
                    || !MountChests.InReach(mount, world.Camera.Position, World.InteractionReach)
                : target.IsCart
                ? world.Railway.Carts.Find(target.CartId) is not { } cart
                    || !RailwaySystem.CartChestInReach(world.Camera.Position, cart.Position, World.InteractionReach)
                : !ChestAccess.InReach(world.Camera.Position, target.X, target.Y, target.Z, World.InteractionReach);
            if (outOfReach) Close();
            return;
        }
        if (ChestTargets.StillOpen(world, view.Target, world.Camera.Position) == null)
            Close();
    }

    /// <summary>
    /// A left click while the chest panel is up: the search field takes focus, a row of the chest moves one unit into the
    /// inventory, with shift held the whole stack, or with ctrl held asks how many (<see cref="ClickTake"/>). True when the
    /// click was on the card and is spent.
    /// </summary>
    internal bool HandleClick(Vector2 windowPosition)
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return false;
        var screen = renderManager.Ui.ScreenSize;
        var point = renderManager.Ui.ToCanvas(windowPosition);
        var view = world.ChestPanel;

        if (ChestCardLayout.SearchBox(screen).Contains(point))
        {
            inventoryView.Focus = InventoryFocus.ChestSearch;
            return true;
        }
        if (!ChestCardLayout.Contains(point, screen)) return false;
        if (ChestCardLayout.LootAllButton(screen).Contains(point))
        {
            Send(world, ChestMove.LootAll());
            return true;
        }
        if (ChestCardLayout.QuickStackButton(screen).Contains(point))
        {
            Send(world, ChestMove.QuickStack());
            return true;
        }

        var rows = view.Rows();
        var offset = ChestCardLayout.ClampedOffset(view.ScrollOffset, rows.Count, screen);
        if (ChestCardLayout.RowAt(point, screen, offset, rows.Count) is not { } row) return true;
        ClickTake(world, rows[row], panel.StackShare, point);
        return true;
    }

    /// <summary>The wheel over the chest card scrolls its list; true when the card took it.</summary>
    internal bool HandleScroll(Vector2 windowPosition, float wheelY)
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return false;
        var screen = renderManager.Ui.ScreenSize;
        if (!ChestCardLayout.Contains(renderManager.Ui.ToCanvas(windowPosition), screen)) return false;
        var view = world.ChestPanel;
        var rows = view.Rows();
        view.ScrollOffset = ChestCardLayout.ClampedOffset(
            view.ScrollOffset - wheelY * ChestCardLayout.RowHeight * ChestCardLayout.WheelStepRows, rows.Count, screen);
        return true;
    }

    /// <summary>Moves <paramref name="count"/> units (0 = the whole slot) out of a chest slot into the inventory: a
    /// click on a chest row, the amount popup's TAKE and the scenario runner's chest row.</summary>
    internal void Withdraw(World world, int slot, int count) => Send(world, ChestMove.Withdraw(slot, count));

    /// <summary>A click on a chest row: <paramref name="share"/> of its slot moves into the inventory, the popup that asks
    /// how many opening beside the canvas point <paramref name="anchor"/>.</summary>
    internal void ClickTake(World world, int slot, StackShare share, Vector2 anchor)
    {
        if (share == StackShare.Ask) AskTake(world, slot, anchor);
        else Withdraw(world, slot, share == StackShare.All ? 0 : 1);
    }

    /// <summary>
    /// The ctrl-click on a chest row: a stack of more than one opens the amount popup beside the canvas point
    /// <paramref name="anchor"/>; a single unit, or a tool or piece of gear, moves at once.
    /// </summary>
    internal void AskTake(World world, int slot, Vector2 anchor)
    {
        if (world.ChestPanel.Contents is not { } chest || slot < 0 || slot >= chest.SlotCount || chest[slot].IsEmpty) return;
        var item = chest[slot];
        if (item.Instance != null || item.Count <= 1) Withdraw(world, slot, 0);
        else panel.Amount.Open(AmountPurpose.Take, item.Id, slot, item.Count, anchor);
    }

    /// <summary>Moves a whole chest slot into the inventory and shows it in the hotbar slot it was dropped on.</summary>
    internal void WithdrawToHotbar(World world, int slot, int hotbarSlot) =>
        Send(world, ChestMove.WithdrawToHotbar(slot, hotbarSlot));

    /// <summary>Moves <paramref name="count"/> units (0 = all of them) of a stackable from the inventory into the open
    /// chest: a hotbar or row drag moves all, the amount popup's DEPOSIT its count. A creative player's deposit makes what it
    /// does not own, all of nothing being one full chest stack (a single tool or piece of gear).</summary>
    internal void DepositStack(ushort id, int count)
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return;
        if (!panel.BrowseCreative)
        {
            Send(world, ChestMove.DepositStack(id, count));
            return;
        }
        if (Inventory.IsInstanceKind(id)) count = 1;
        else if (count <= 0) count = world.Inventory.CountFor(id) is var held and > 0 ? held : ChestConfig.MaxStack;
        Send(world, ChestMove.CreativeDeposit(id, count));
    }

    /// <summary>
    /// A click on an inventory row of a stackable while the chest is open: one unit goes in, with shift held all
    /// of it, or with ctrl held the amount popup asks how many (<see cref="AskDeposit"/>).
    /// </summary>
    internal void ClickDeposit(ushort id, StackShare share, Vector2 anchor)
    {
        if (share == StackShare.Ask) AskDeposit(id, anchor);
        else DepositStack(id, share == StackShare.All ? 0 : 1);
    }

    /// <summary>The ctrl-click on an inventory row of a stackable: more than one held opens the amount popup beside the
    /// canvas point <paramref name="anchor"/>, a single unit (or a creative row's tool or piece of gear) goes in at once.</summary>
    internal void AskDeposit(ushort id, Vector2 anchor)
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return;
        // A lantern takes fuel only: nothing to ask about the rest
        if (world.ChestPanel.LanternInstance != null && !LanternState.Accepts(id)) return;
        var held = Depositable(world, id);
        if (held <= 1) DepositStack(id, 0);
        else panel.Amount.Open(AmountPurpose.Deposit, id, -1, held, anchor);
    }

    /// <summary>The most units of <paramref name="id"/> the amount popup offers to deposit: what the player holds, and for a
    /// creative player at least one full chest stack (one of a tool or piece of gear).</summary>
    internal int Depositable(World world, ushort id)
    {
        if (!panel.BrowseCreative) return world.Inventory.CountFor(id);
        return Inventory.IsInstanceKind(id) ? 1 : Math.Max(world.Inventory.CountFor(id), ChestConfig.MaxStack);
    }

    /// <summary>Moves a tool or piece of gear from the inventory into the open chest.</summary>
    internal void DepositInstance(int instanceId)
    {
        if (ActiveWorld is not { } world || !world.ChestPanel.IsOpen) return;
        Send(world, ChestMove.DepositInstance(instanceId));
    }

    /// <summary>Stacks what the player holds into the used chests around them (<see cref="NearbyChests"/>), whether or not a
    /// chest is open.</summary>
    internal void StackNearby()
    {
        if (ActiveWorld is not { } world) return;
        if (Connected) session.SendChestStackNearby();
        else NearbyChests.Stack(world, world.Camera.Position, world.Inventory);
    }

    /// <summary>Types a character into the focused chest search field.</summary>
    internal void Type(char c)
    {
        if (ActiveWorld is not { } world) return;
        if (!world.ChestPanel.Search.Text.TryAppend(c)) return;
        world.ChestPanel.ScrollOffset = 0f;
    }

    /// <summary>An editing key (arrows, Home/End, Delete, Backspace, Ctrl+A/C/X/V) in the chest search field; Up and Down are left alone.</summary>
    internal void HandleKey(Key key)
    {
        if (ActiveWorld is not { } world) return;
        if (textKeys.TryHandle(world.ChestPanel.Search.Text, key, upDownJump: false, out var changed) && changed)
            world.ChestPanel.ScrollOffset = 0f;
    }

    // Singleplayer applies the move to the live chest and inventory; connected, the server judges it
    private void Send(World world, ChestMove move)
    {
        if (Connected)
        {
            if (world.ChestPanel.LanternInstance != null) session.SendLanternMove(move);
            else session.SendChestMove(move);
            return;
        }
        if (world.ChestPanel.LanternInstance is { } instance)
            world.Stations.Lanterns.Resolve(world.LocalPlayer.LocalContext(), world.GetChunkManager(), instance, world.ChestPanel.Cell)
                ?.Move(world.Inventory, move);
        else if (world.ChestPanel.Contents is { } chest)
            ChestAccess.Apply(world.Inventory, chest, move, world.Camera.IsCreative);
    }
}
