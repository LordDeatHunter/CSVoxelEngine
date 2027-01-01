using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Forge;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// A work station's recipe list input: a right-click with the station's tool (a hammer on an anvil, a knife on a
/// leather table) on a station holding a stack (<see cref="RightClickOutcome.Forge"/>) opens it, listing only the
/// recipes that input and that many of it can make; a
/// click on a card picks it (<see cref="Simulation.Smithing.SmithingStations.Select"/>, which costs nothing yet) and
/// closes the list, and the tool's left-button hits then work it. The cursor is free and the look frozen while it is
/// up; it closes on a pick, CLOSE, E or Escape, the pause menu, the death screen, putting the tool away, leaving the
/// station's reach or the stack running out. Connected to a server, a pick is predicted here and sent as a
/// <see cref="NetIntentKind.Forge"/> intent; the server's station broadcast is the truth. The same list lists a
/// smeltery's molten metals (<see cref="OpenMetals"/>, an empty hand's <see cref="RightClickOutcome.MetalList"/>), where a
/// card picks the metal its faucets pour (<see cref="NetIntentKind.SelectMetal"/> when connected) and leaves the list
/// up. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class ForgeInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly ClientSession session;

    internal ForgeInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
    {
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.session = session;
    }

    /// <summary>The list's state, which the UI pass draws.</summary>
    internal ForgeView View { get; } = new();

    /// <summary>Whether the list is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the list on the station at <paramref name="cell"/> (the right-click chain judged the tool and the
    /// stack).</summary>
    internal void Open(World w, Vector3 cell)
    {
        if (!w.IsPlaying) return;
        View.Open(((int)cell.X, (int)cell.Y, (int)cell.Z));
        Capture(w, true);
        Update(w);
    }

    /// <summary>Opens the metal list of the smeltery holding <paramref name="cell"/>.</summary>
    internal void OpenMetals(World w, Vector3 cell)
    {
        if (!w.IsPlaying) return;
        View.Open(((int)cell.X, (int)cell.Y, (int)cell.Z), ForgeListKind.Metals);
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the list; <paramref name="recapture"/> false leaves the cursor to whatever is taking over (the
    /// pause menu).</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: closes the list once its station no longer holds a stack (a pool station's list
    /// stays up empty), the tool left the hand or the player left the station's reach, else shows the current stack and
    /// the hover.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        var (x, y, z) = View.Cell;
        var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        if (View.Kind == ForgeListKind.Metals)
        {
            UpdateMetals(w, new Vector3(x, y, z), center);
            return;
        }
        // The reach is measured to the face the ray hits; the center may lie up to a block's half-diagonal further
        if (!w.IsPlaying || w.Stations.Smithing.WorkStations.StateAt(x, y, z) is not { } station
            || (station.InputCount == 0 && !station.Pool)
            || BlockType.ById[station.BlockId] is not { WorkStation: { } profile } block
            || !Mining.IsStationTool(w.Inventory.HeldItem, profile)
            || Vector3.Distance(w.Camera.Position, center) > World.InteractionReach + 1f)
        {
            Close();
            return;
        }
        View.Show(profile, block.DisplayName, station.InputId, station.InputCount, station.SelectedResultId,
            station.ExtraId, station.ExtraCount);
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    // The metal list closes once the smeltery is gone, an item other than a block is taken in hand or the player left its reach. The
    // smeltery is looked up by the clicked cell itself: its center truncated back to ints lands one cell off at a
    // negative coordinate, outside an edge cell, which closed the list the frame it opened and snapped the look
    private void UpdateMetals(World w, Vector3 cell, Vector3 center)
    {
        if (!w.IsPlaying || !SmelteryInteractions.HandOpensMetalList(w.Inventory)
            || !w.Interactions.Smeltery.SmelteryAt(cell, out var anchor)
            || w.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is not { } furnace
            || Vector3.Distance(w.Camera.Position, center) > World.InteractionReach + 1f)
        {
            Close();
            return;
        }
        var name = BlockType.ById[furnace.AnchorId]?.DisplayName ?? "Smeltery";
        View.ShowMetals(name, furnace.Contents, furnace.SelectedMaterial);
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on a recipe card or CLOSE: what the
    /// button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        View.IsOpen && ForgeLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, View.CardCount,
            out _) is ForgeHitKind.Recipe or ForgeHitKind.Close;

    /// <summary>Routes one left-click on the list: a card picks its recipe, CLOSE closes.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        switch (ForgeLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, View.CardCount,
                    out var card))
        {
            case ForgeHitKind.Recipe:
                Pick(w, card);
                break;
            case ForgeHitKind.Close:
                Close();
                break;
        }
    }

    /// <summary>A click on card <paramref name="card"/> (0-based), the scenario seam; false when no such card is
    /// listed.</summary>
    internal bool Pick(int card)
    {
        if (Program.ActiveWorld is not { } w || card < 0 || card >= View.CardCount) return false;
        Pick(w, card);
        return true;
    }

    // Picks the card's recipe for the tool to work: locally in singleplayer; connected, predicted here and sent for
    // the server to judge. The list closes so the hammering can start.
    private void Pick(World w, int card)
    {
        if (View.Kind == ForgeListKind.Metals)
        {
            PickMetal(w, View.Metals[card].MaterialId);
            return;
        }
        var recipe = View.Recipes[card];
        var (x, y, z) = View.Cell;
        var cell = new Vector3(x, y, z);
        if (!w.Stations.Smithing.Select(cell, recipe.ResultId)) return;
        if (session.Client != null)
            w.Intents.RaiseIntent(WorldIntent.Forge(w.Camera.Position, w.Camera.LastAimDirection, cell, recipe.ResultId));
        var name = Inventory.DisplayName(recipe.ResultId);
        w.Hud.Toast.Show(View.BareHanded
            ? $"Shape the {name}: hold the left button ({recipe.Hits} hits)"
            : $"Work the {name}: {recipe.Hits} hits");
        Close();
    }

    // Picks the metal the smeltery's faucets pour: locally, and connected, predicted here and sent for the server. The
    // list stays up, its picked card marked, so another metal can be picked or CLOSE pressed
    private void PickMetal(World w, byte materialId)
    {
        var (x, y, z) = View.Cell;
        var cell = new Vector3(x, y, z);
        if (!w.Interactions.Smeltery.Select(cell, materialId)) return;
        if (session.Client != null)
            w.Intents.RaiseIntent(WorldIntent.SelectMetal(w.Camera.Position, w.Camera.LastAimDirection, cell, materialId));
        var name = ContentRegistry.MoltenMaterialById(materialId)?.MetalName ?? "metal";
        w.Hud.Toast.Show($"The faucet pours {name}");
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
