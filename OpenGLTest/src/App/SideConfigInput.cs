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
using VoxelEngine.UI.Machines;
using VoxelEngine.UI.SideConfig;

namespace VoxelEngine.App;

/// <summary>
/// The side configuration input (plans/TODO.md P-20): a right-click on a pipe or a machine with what may configure it
/// (<see cref="RightClickOutcome.SideConfig"/>) opens a pipe's panel or a machine's screen (<see cref="MachineScreenInput"/>).
/// On a pipe a click on a role button sets that side's role and one on the LINKED/CUT toggle switches that side's connection
/// (<see cref="SideConfigInteraction.Apply"/>). The
/// cursor is free and the look frozen while it is up; it closes on CLOSE, E or Escape, the pause menu, the death screen,
/// putting the wrench away, leaving the block's reach or the block going. Connected to a server, a change is predicted here
/// and sent as a <see cref="NetIntentKind.SideConfig"/> intent; the station snapshot (the roles) and the cell changes (a
/// pipe's connections) are the truth, and the panel shows whatever the world holds each frame. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class SideConfigInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private MachineScreenInput Machines => field ??= new MachineScreenInput(this, session);

    /// <summary>The panel's state, which the UI pass draws.</summary>
    internal SideConfigView View { get; } = new();

    /// <summary>Whether the panel is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the panel on the pipe or machine at <paramref name="cell"/>.</summary>
    internal void Open(World w, Vector3 cell)
    {
        if (!w.IsPlaying) return;
        var at = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        var machine = SideConfigInteraction.TargetAt(w.GetChunkManager(), at) == SideConfigInteraction.Target.Machine;
        View.Open(at, machine ? Machines.Open(w, at) : null);
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the panel; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        if (View.Machine != null) Machines.Close();
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: closes the panel once what opened it left the hand, the block is gone or out of reach,
    /// else shows each side as the world holds it and the hover.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        var cell = View.Cell;
        var chunks = w.GetChunkManager();
        var target = SideConfigInteraction.TargetAt(chunks, cell);
        var center = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
        var open = View.Machine != null ? SideConfigInteraction.Target.Machine : SideConfigInteraction.Target.Pipe;
        if (!w.IsPlaying || target != open || !SideConfigInteraction.MayConfigure(w.Inventory.HeldItem, chunks, cell)
            || Vector3.Distance(w.Camera.Position, center) > World.InteractionReach + 1f
            || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state))
        {
            Close();
            return;
        }
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
        if (View.Machine is { } machine)
        {
            Machines.Fill(w, cell, machine);
            return;
        }
        var roles = w.Interactions.SideConfig.RolesFor(cell, target);
        View.Title = BlockType.ById[id]?.DisplayName ?? "";
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            View.Roles[face] = roles.RoleOf(cell, face);
            View.Connected[face] = !PipeShape.IsOff(state, face);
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
    }

    // What a left-click at a canvas point of a pipe's panel lands on
    private SideConfigHitKind HitAt(Vector2 point, out int face, out SideRole role) =>
        SideConfigLayout.HitAt(point, renderManager.Ui.ScreenSize, out face, out role, View.PortNames.Select(p => p != null).ToArray());

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on one of the panel's buttons: what the
    /// button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos)
    {
        if (!View.IsOpen) return false;
        var point = renderManager.Ui.ToCanvas(windowPos);
        return View.Machine is { } machine
            ? MachineScreenLayout.HitAt(point, renderManager.Ui.ScreenSize, machine).Kind is not (MachineHitKind.None or MachineHitKind.Panel)
            : HitAt(point, out _, out _) is not (SideConfigHitKind.None or SideConfigHitKind.Panel);
    }

    /// <summary>Routes one left-click on the panel: a role button sets that role, a toggle switches the connection, CLOSE
    /// closes.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        var point = renderManager.Ui.ToCanvas(windowPos);
        if (View.Machine is { } machine)
        {
            Machines.HandleClick(w, machine, point, renderManager.Ui.ScreenSize);
            return;
        }
        switch (HitAt(point, out var face, out var role))
        {
            case SideConfigHitKind.Port:
            {
                // AUTO, then each port in turn, then AUTO again
                var next = View.Ports[face] + 1;
                Set(w, face, View.Roles[face], View.Connected[face],
                    next < View.PortNames[face]!.Length ? next : SideRoles.AutoPort);
                break;
            }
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
            w.Intents.RaiseIntent(WorldIntent.SideConfig(w.Camera.Position, w.Camera.LastAimDirection,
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
            w.Intents.RaiseIntent(WorldIntent.PickRecipe(w.Camera.Position, w.Camera.LastAimDirection,
                new Vector3(cell.X, cell.Y, cell.Z), pick));
        ShowRecipes(false);
        Update(w);
    }

    /// <summary>Shows a machine's recipe grid (<paramref name="on"/>) or the machine, as CHANGE RECIPE and BACK would.</summary>
    internal void ShowRecipes(bool on)
    {
        if (View.Machine is { } machine) machine.RecipeMode = on;
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
