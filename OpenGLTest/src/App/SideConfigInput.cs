using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.SideConfig;

namespace VoxelEngine.App;

/// <summary>
/// The wrench's side configuration input (plans/TODO.md P-20): a right-click with a wrench on an item pipe, a crusher or a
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
        View.Title = BlockType.ById[id]?.DisplayName ?? "";
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            View.Roles[face] = roles.RoleOf(cell, face);
            View.Connected[face] = !View.IsPipe || !PipeShape.IsOff(state, face);
            var (dx, dy, dz) = SideRoles.Faces[face];
            var against = chunks.GetBlockGlobal(cell.X + dx, cell.Y + dy, cell.Z + dz);
            View.Neighbors[face] = against != 0 && !BlockType.IsFluid(against) ? BlockType.ById[against]?.DisplayName : null;
        }
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Routes one left-click on the panel: a role button sets that role, a toggle switches the connection, CLOSE
    /// closes.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        switch (SideConfigLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, View.IsPipe,
                    out var face, out var role))
        {
            case SideConfigHitKind.Role:
                Set(w, face, role, View.Connected[face]);
                break;
            case SideConfigHitKind.Connection:
                Set(w, face, View.Roles[face], !View.Connected[face]);
                break;
            case SideConfigHitKind.Close:
                Close();
                break;
        }
    }

    /// <summary>Sets side <paramref name="face"/> as a click would: the scenario seam.</summary>
    internal void Set(World w, int face, SideRole role, bool connected)
    {
        var cell = View.Cell;
        if (!w.Interactions.SideConfig.Apply(cell, face, role, connected)) return;
        if (session.Client != null)
            w.RaiseIntent(WorldIntent.SideConfig(w.Camera.Position, w.Camera.LastAimDirection,
                new Vector3(cell.X, cell.Y, cell.Z), face, role, connected));
        Update(w);
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
