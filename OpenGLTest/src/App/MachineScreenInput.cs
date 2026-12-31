using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Machines;

namespace VoxelEngine.App;

/// <summary>
/// Fills a machine's screen (<see cref="MachineView"/>) from the world every frame and answers its clicks for
/// <see cref="SideConfigInput"/>, which opens and closes it. What the machine waits for and what the chests against it hold come
/// as a <see cref="MachineReport"/>: taken here in singleplayer, the server's when connected. Main thread only.
/// </summary>
internal sealed class MachineScreenInput(SideConfigInput owner, ClientSession session)
{
    private MachineReport? _report;
    private long _reportAt;

    /// <summary>The screen of the machine at <paramref name="cell"/>, opened on the side that most likely wants setting.</summary>
    internal MachineView Open(World w, (int X, int Y, int Z) cell)
    {
        session.SendMachineWatch(cell);
        _report = null;
        var view = new MachineView();
        Fill(w, cell, view);
        view.Selected = view.Lanes(true).Concat(view.Lanes(false)).Append(SideRoles.Up).First();
        return view;
    }

    internal void Close() => session.SendMachineWatch(null);

    internal void Fill(World w, (int X, int Y, int Z) cell, MachineView view)
    {
        var chunks = w.GetChunkManager();
        var kind = MachineManager.KindAt(chunks, cell);
        var type = BlockType.ById[chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z)];
        if (type?.Power is not { } profile) return;
        view.Kind = kind;
        view.BlockId = type.Id;
        view.Name = type.DisplayName;
        var report = ReportOf(w, cell);
        view.Status = report?.Status;
        view.Stocks = report?.Sides ?? [];
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            view.Roles[face] = w.Stations.Machines.Ports.RoleOf(cell, face);
            view.Links[face] = MachineSides.Look(chunks, cell, face);
        }
        var state = w.Stations.Machines.StateAt(cell);
        view.Recipes = MachineRecipes.For(kind);
        view.Picked = w.Stations.Machines.PickAt(cell, kind);
        view.Recipe = view.Picked != MachineRecipes.Auto ? view.Recipes[view.Picked]
            : state != null ? w.Stations.Machines.RecipeFor(cell, kind, state)
            : null;
        view.Held = state?.Held ?? [];
        view.Progress = Math.Clamp(w.Stations.Machines.WorkCycle(cell, profile, chunks) ?? 0f, 0f, 1f);
        view.Seconds = profile.Seconds;
        view.Speed = w.Stations.Power.SpeedAt(cell);
        var network = w.Stations.Power.NetworkAt(cell);
        view.Draw = network?.Draw ?? 0f;
        view.Capacity = network?.Capacity ?? 0f;
        view.Watered = kind == MachineKind.Wash ? w.Stations.Machines.Watered(cell, chunks) : null;
    }

    private MachineReport? ReportOf(World w, (int X, int Y, int Z) cell)
    {
        if (w.IsClientMode)
        {
            // The last word stands until the next, so the screen never blinks
            if (session.MachineReport is { } sent && sent.Cell == cell) _report = sent;
            return _report;
        }
        var now = Environment.TickCount64;
        if (_report != null && now - _reportAt < MachineConfig.ReportSeconds * 1000f) return _report;
        _reportAt = now;
        return _report = MachineReport.Of(cell, w.Stations.Machines, w.GetChunkManager(), w.Stations.Chests);
    }

    internal void HandleClick(World w, MachineView view, Vector2 point, Vector2 canvas)
    {
        var hit = MachineScreenLayout.HitAt(point, canvas, view);
        switch (hit.Kind)
        {
            case MachineHitKind.Close:
                owner.Close();
                break;
            case MachineHitKind.Side:
                view.Selected = hit.Face;
                break;
            case MachineHitKind.Role:
                owner.Set(w, hit.Face, hit.Role, true, SideRoles.AutoPort);
                break;
            case MachineHitKind.Recipes:
                view.RecipeMode = !view.RecipeMode;
                break;
            case MachineHitKind.RecipeCell:
                owner.Pick(w, hit.Pick);
                owner.ShowRecipes(false);
                break;
        }
    }
}
