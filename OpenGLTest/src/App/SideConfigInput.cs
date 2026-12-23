using System.Numerics;
using Silk.NET.Input;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.SideConfig;

namespace VoxelEngine.App;

/// <summary>
/// The wrench's side configuration input (plans/TODO.md P-20): a right-click with a wrench on an item pipe, a stamp mill or a
/// sawmill (<see cref="RightClickOutcome.SideConfig"/>) opens the panel; a click on a role button sets that side's role,
/// a click on a pipe's LINKED/CUT toggle switches that side's connection (<see cref="SideConfigInteraction.Apply"/>). The
/// cursor is free and the look frozen while it is up; it closes on CLOSE, E or Escape, the pause menu, the death screen,
/// putting the wrench away, leaving the block's reach or the block going. Connected to a server, a change is predicted here
/// and sent as a <see cref="NetIntentKind.SideConfig"/> intent; the station snapshot (the roles) and the cell changes (a
/// pipe's connections) are the truth, and the panel shows whatever the world holds each frame. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class SideConfigInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    /// <summary>The panel's state, which the UI pass draws.</summary>
    internal SideConfigView View { get; } = new();

    /// <summary>Whether the panel is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the panel on the pipe or machine at <paramref name="cell"/>.</summary>
    internal void Open(World w, Vector3 cell)
    {
        if (!w.IsPlaying) return;
        View.Open(((int)cell.X, (int)cell.Y, (int)cell.Z));
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the panel; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: closes the panel once the wrench left the hand, the block is gone or out of reach,
    /// else shows each side as the world holds it and the hover.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        var cell = View.Cell;
        var chunks = w.GetChunkManager();
        var target = SideConfigInteraction.TargetAt(chunks, cell);
        var center = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
        if (!w.IsPlaying || target == SideConfigInteraction.Target.None || !SideConfigInteraction.IsWrench(w.Inventory.HeldItem)
            || Vector3.Distance(w.Camera.Position, center) > World.InteractionReach + 1f
            || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state))
        {
            Close();
            return;
        }
        var roles = w.Interactions.SideConfig.RolesFor(cell, target);
        View.IsPipe = target == SideConfigInteraction.Target.Pipe;
        View.Recipes.Clear();
        View.Picked = MachineRecipes.Auto;
        if (!View.IsPipe)
        {
            var kind = MachineManager.KindAt(chunks, cell);
            foreach (var recipe in MachineRecipes.For(kind))
                View.Recipes.Add((recipe.ResultId, recipe.ResultCount, Inventory.DisplayName(recipe.ResultId)));
            View.Picked = w.Machines.PickAt(cell, kind);
        }
        if (View.Recipes.Count == 0) View.RecipeMode = false;
        View.Title = BlockType.ById[id]?.DisplayName ?? "";
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            View.Roles[face] = roles.RoleOf(cell, face);
            View.Connected[face] = !View.IsPipe || !PipeShape.IsOff(state, face);
            var (dx, dy, dz) = SideRoles.Faces[face];
            var against = chunks.GetBlockGlobal(cell.X + dx, cell.Y + dy, cell.Z + dz);
            View.Neighbors[face] = against != 0 && !BlockType.IsFluid(against) ? BlockType.ById[against]?.DisplayName : null;
            // Only an item pipe works a station's named ports; a fluid pipe into a boiler or smeltery names the block alone
            var ports = PipeShape.KindOf(id) == PipeKind.Item
                ? StationPorts.PortsAt(chunks, (cell.X + dx, cell.Y + dy, cell.Z + dz), out _)
                : [];
            View.PortNames[face] = ports.Count > 0 ? ports.Select(StationPortCatalog.NameOf).ToArray() : null;
            View.Ports[face] = roles.PortOf(cell, face);
        }
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    // What a left-click at a canvas point lands on, on whichever of the two pages is up
    private SideConfigHitKind HitAt(Vector2 point, out int face, out SideRole role, out int pick)
    {
        face = 0;
        role = default;
        pick = 0;
        if (View.RecipeMode)
            return SideConfigLayout.RecipeHitAt(point, renderManager.Ui.ScreenSize, View.Recipes.Count, out pick);
        var portable = View.PortNames.Select(p => p != null).ToArray();
        return SideConfigLayout.HitAt(point, renderManager.Ui.ScreenSize, View.IsPipe, View.Recipes.Count > 0,
            out face, out role, portable);
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on one of the panel's buttons: what the
    /// button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        View.IsOpen && HitAt(renderManager.Ui.ToCanvas(windowPos), out _, out _, out _)
            is not (SideConfigHitKind.None or SideConfigHitKind.Panel);

    /// <summary>Routes one left-click on the panel: a role button sets that role, a toggle switches the connection, CLOSE
    /// closes.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        var point = renderManager.Ui.ToCanvas(windowPos);
        var hit = HitAt(point, out var face, out var role, out var pick);
        if (View.RecipeMode)
        {
            switch (hit)
            {
                case SideConfigHitKind.RecipeCell:
                    Pick(w, pick);
                    break;
                case SideConfigHitKind.Recipes:
                    View.RecipeMode = false;
                    break;
                case SideConfigHitKind.Close:
                    Close();
                    break;
            }
            return;
        }
        switch (hit)
        {
            case SideConfigHitKind.Port:
            {
                // AUTO, then each port in turn, then AUTO again
                var next = View.Ports[face] + 1;
                Set(w, face, View.Roles[face], View.Connected[face],
                    next < View.PortNames[face]!.Length ? next : SideRoles.AutoPort);
                break;
            }
            case SideConfigHitKind.Recipes:
                View.RecipeMode = true;
                break;
            case SideConfigHitKind.Role:
                Set(w, face, role, View.Connected[face], View.Ports[face]);
                break;
            case SideConfigHitKind.Connection:
                Set(w, face, View.Roles[face], !View.Connected[face], View.Ports[face]);
                break;
            case SideConfigHitKind.Close:
                Close();
                break;
        }
    }

    /// <summary>Sets side <paramref name="face"/> as a click would, on station port <paramref name="port"/> (-1 auto): the
    /// scenario seam.</summary>
    internal void Set(World w, int face, SideRole role, bool connected, int port)
    {
        var cell = View.Cell;
        if (!w.Interactions.SideConfig.Apply(cell, face, role, connected, port)) return;
        if (session.Client != null)
            w.RaiseIntent(WorldIntent.SideConfig(w.Camera.Position, w.Camera.LastAimDirection,
                new Vector3(cell.X, cell.Y, cell.Z), face, role, connected, port));
        Update(w);
    }

    /// <summary>Sets the machine to work recipe <paramref name="pick"/> (-1 auto) as a click on the grid would: the scenario
    /// seam. Predicted here and, connected, sent as a <see cref="NetIntentKind.PickRecipe"/> intent.</summary>
    internal void Pick(World w, int pick)
    {
        var cell = View.Cell;
        if (!w.Interactions.SideConfig.ApplyPick(cell, pick)) return;
        if (session.Client != null)
            w.RaiseIntent(WorldIntent.PickRecipe(w.Camera.Position, w.Camera.LastAimDirection,
                new Vector3(cell.X, cell.Y, cell.Z), pick));
        Update(w);
    }

    /// <summary>Shows the recipe grid (<paramref name="on"/>) or the side rows, as the RECIPE button would.</summary>
    internal void ShowRecipes(bool on) => View.RecipeMode = on && View.Recipes.Count > 0;

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
