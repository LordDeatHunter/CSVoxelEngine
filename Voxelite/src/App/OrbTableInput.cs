using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Interaction;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.OrbTable;

namespace VoxelEngine.App;

/// <summary>
/// The orb table screen's input: a right-click on an orb table (<see cref="RightClickOutcome.OrbTable"/>) opens it; a click
/// on a gas picks it (on the picked one, or on CLEAR, it is cleared), INFUSE starts one orb or stops it, and a click on an
/// orb moves one across, with Shift all of them, with Ctrl as many as the popup is told
/// (<see cref="OrbTableAmountInput"/>). The cursor is free and the look frozen while it is up; it closes on CLOSE, E or
/// Escape, the pause menu, the death screen, leaving the table's reach or the table going. Every press is one
/// <see cref="OrbTableMove"/>, applied here in singleplayer and sent as a <see cref="NetIntentKind.OrbTable"/> intent when
/// connected: nothing is predicted, the screen shows what the server's snapshots say. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class OrbTableInput
{
    // The pipes are searched for gas this often while the screen is up: often enough to look live
    private const long GasSearchMilliseconds = 200;

    private readonly InputManager _inputManager;
    private readonly RenderManager _renderManager;
    private readonly ClientSession _session;
    private readonly InventoryPanelInput _panel;
    private readonly TextFieldKeys _keys;
    private HashSet<ArcanaOrb> _gases = [];
    private long _gasesAt = long.MinValue;

    internal OrbTableInput(InputManager inputManager, RenderManager renderManager, ClientSession session, InventoryPanelInput panel)
    {
        _inputManager = inputManager;
        _renderManager = renderManager;
        _session = session;
        _panel = panel;
        _keys = new TextFieldKeys(inputManager);
        Amount = new OrbTableAmountInput(renderManager, this);
    }

    /// <summary>The screen's state, which the UI pass draws.</summary>
    internal OrbTableView View { get; } = new();

    /// <summary>The screen's "how many?" popup, which owns the keyboard and the mouse while it is up.</summary>
    internal OrbTableAmountInput Amount { get; }

    /// <summary>Whether the screen is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the screen on the table at <paramref name="cell"/>.</summary>
    internal void Open(World w, Vector3 cell)
    {
        if (!w.IsPlaying) return;
        View.Open(((int)cell.X, (int)cell.Y, (int)cell.Z));
        _gasesAt = long.MinValue;
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the screen; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>E or Escape: the popup goes before the screen under it.</summary>
    internal void Back()
    {
        if (Amount.IsOpen) Amount.Close();
        else Close();
    }

    /// <summary>Every playing frame: closes the screen once the table is gone or out of reach, else shows it as the world
    /// holds it.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        var cell = View.Cell;
        if (!w.IsPlaying || !w.Interactions.Arcana.OrbTable.InReach(w.Camera.AimEye, cell))
        {
            Close();
            return;
        }
        var chunks = w.GetChunkManager();
        var now = Environment.TickCount64;
        if (_gasesAt == long.MinValue || now - _gasesAt >= GasSearchMilliseconds)
        {
            _gases = w.Stations.Works.GasAt(chunks, cell);
            _gasesAt = now;
        }
        View.Refresh(w.Stations.Works.OrbTables.StateAt(cell), OrbTableState.TierOf(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z)), _gases,
            w.Stations.Works.BlockOf(cell, _gases), w.Inventory, w.Camera.IsCreative);
        Amount.Update(w, _panel.UiPointerCanvas());
    }

    private OrbTableHit HitAt(Vector2 windowPos) => OrbTableLayout.HitAt(_renderManager.Ui.ToCanvas(windowPos),
        _renderManager.Ui.ScreenSize, View.Picks.Count, View.Piped, View.Filled.Count, View.Carried.Count);

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would do something: what the button click sounds
    /// answer to.</summary>
    internal bool OverButton(Vector2 windowPos)
    {
        if (Amount.IsOpen) return Amount.OverButton(windowPos);
        return HitAt(windowPos).Kind switch
        {
            OrbTableHitKind.Close or OrbTableHitKind.Pick or OrbTableHitKind.Filled or OrbTableHitKind.Carried => true,
            OrbTableHitKind.Clear => View.Aspect != null,
            OrbTableHitKind.Infuse => View.InfuseReady,
            OrbTableHitKind.Cradle => View.FillingTier > 0,
            OrbTableHitKind.Empties => View.Empties.Count > 0,
            _ => false,
        };
    }

    /// <summary>A left press: only the popup's slider answers to one.</summary>
    internal void HandlePress(Vector2 windowPos)
    {
        if (Amount.IsOpen) Amount.HandlePress(windowPos);
    }

    /// <summary>A left release, on whatever is under it.</summary>
    internal void HandleRelease(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        if (Amount.IsOpen)
        {
            Amount.HandleRelease(windowPos);
            return;
        }
        var hit = HitAt(windowPos);
        var anchor = _renderManager.Ui.ToCanvas(windowPos);
        switch (hit.Kind)
        {
            case OrbTableHitKind.Close:
                Close();
                break;
            case OrbTableHitKind.Pick:
                var aspect = View.Picks[hit.Index];
                Do(w, OrbTableMove.Pick(ReferenceEquals(aspect, View.Aspect) ? null : aspect));
                break;
            case OrbTableHitKind.Clear when View.Aspect != null:
                Do(w, OrbTableMove.Pick(null));
                break;
            case OrbTableHitKind.Infuse when View.InfuseReady:
                Do(w, OrbTableMove.Infuse(!View.Infusing));
                break;
            case OrbTableHitKind.Cradle when View.FillingTier > 0:
                Do(w, OrbTableMove.TakePartial());
                break;
            case OrbTableHitKind.Empties when View.Empties.Count > 0:
                if (Asks(AmountPurpose.Take, View.Empties, anchor, out var empties)) break;
                Do(w, OrbTableMove.TakeEmpties(empties));
                break;
            case OrbTableHitKind.Filled:
                var filled = View.Filled[hit.Index];
                if (Asks(AmountPurpose.Take, filled, anchor, out var taken)) break;
                Do(w, OrbTableMove.TakeFilled(filled.Id, taken));
                break;
            case OrbTableHitKind.Carried:
                var carried = View.Carried[hit.Index];
                if (carried.InstanceId != 0)
                {
                    Do(w, OrbTableMove.PutPartial(carried.InstanceId));
                    break;
                }
                if (Asks(AmountPurpose.Deposit, carried, anchor, out var put)) break;
                Do(w, OrbTableMove.PutEmpties(carried.Id, put));
                break;
        }
    }

    // How many of a stack the click moves (0 for all), or the popup opened to ask, true
    private bool Asks(AmountPurpose purpose, OrbTableStack stack, Vector2 anchor, out int count)
    {
        var share = _keys.StackShare;
        count = share == StackShare.One ? 1 : 0;
        if (share != StackShare.Ask || stack.Count <= 1) return false;
        Amount.Open(purpose, stack, anchor);
        return true;
    }

    /// <summary>Makes one move at the open table as a click would (the scenario seam too).</summary>
    internal void Do(World w, OrbTableMove move)
    {
        if (_session.Client != null)
            w.Intents.RaiseIntent(WorldIntent.OrbTable(w.Camera.AimEye, w.Camera.LastAimDirection, View.Cell, move));
        else
            w.Interactions.Arcana.OrbTable.Apply(View.Cell, w.LocalPlayer.LocalContext(), move);
        Update(w);
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        _inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
