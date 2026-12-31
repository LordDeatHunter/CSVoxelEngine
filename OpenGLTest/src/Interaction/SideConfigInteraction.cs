using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Interaction;

/// <summary>
/// The wrench's side configuration (plans/TODO.md P-20): a right-click with a wrench (<see cref="ItemUseAction.ConfigureSides"/>)
/// on an item or fluid pipe, a stamp mill or a sawmill opens its panel (<see cref="TryOpen"/>, the local player's own business), and
/// each change on it is one <see cref="Apply"/>: a side's role (<see cref="SideRoles"/>: the pipe's or the machine's) and,
/// on a pipe, whether that side connects at all (a bit of the pipe's state byte, <see cref="PipeShape.IsOff"/>, written
/// through the edit hooks so it meshes, saves and reaches every client as a cell change). Singleplayer applies it here; a
/// connected client predicts it here and sends a <see cref="Networking.NetIntentKind.SideConfig"/> intent, which the server
/// applies the same way.
/// </summary>
internal sealed class SideConfigInteraction(World world, ChunkManager chunks, Action<Vector3, byte> writeState)
{
    /// <summary>What a cell's side configuration is for: nothing, a pipe or a machine.</summary>
    internal enum Target : byte
    {
        None,
        Pipe,
        Machine,
    }

    /// <summary>Whether <paramref name="item"/> opens side configurations (a wrench).</summary>
    internal static bool IsWrench(Item? item) => item?.UseAction == ItemUseAction.ConfigureSides;

    /// <summary>Whether <paramref name="held"/> works the side configuration at <paramref name="cell"/>: a wrench, or an empty
    /// hand on a machine that holds no stack of its own (an assembler), where a bare click would do nothing else.</summary>
    internal static bool MayConfigure(Item? held, ChunkManager chunks, (int X, int Y, int Z) cell) =>
        IsWrench(held) || held == null && MachineManager.KindAt(chunks, cell) is var kind
            && MachineKinds.HasRecipes(kind) && !MachineKinds.HoldsInput(kind);

    /// <summary>What the block at <paramref name="cell"/> is configured as.</summary>
    internal static Target TargetAt(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) return Target.None;
        if (PipeShape.KindOf(id) != PipeKind.None) return Target.Pipe;
        return MachineKinds.HasRecipes(MachineManager.KindAt(chunks, cell)) ? Target.Machine : Target.None;
    }

    /// <summary>The side roles that hold the roles of the <paramref name="target"/> at <paramref name="cell"/>: an item pipe's,
    /// a fluid pipe's, a gas pipe's or a machine's.</summary>
    internal SideRoles RolesFor((int X, int Y, int Z) cell, Target target)
    {
        if (target != Target.Pipe) return world.Stations.Machines.Ports;
        return PipeShape.KindOf(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z)) switch
        {
            PipeKind.Fluid => world.Stations.FluidPipes.Ports,
            PipeKind.Gas => world.Stations.Works.GasPipes.Ports,
            _ => world.Stations.Pipes.Ports,
        };
    }

    /// <summary>A right-click on a pipe or a machine with what may configure it (<see cref="MayConfigure"/>) claims the click and names the cell, whose
    /// panel the local player opens; it changes nothing.</summary>
    internal bool TryOpen(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        cell = default;
        var held = player.Inventory.HeldItem;
        if (held != null && !IsWrench(held) || !player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var at = MachineManager.AnchorOf(chunks, ((int)hit.X, (int)hit.Y, (int)hit.Z));
        if (TargetAt(chunks, at) == Target.None || !MayConfigure(held, chunks, at)) return false;
        cell = new Vector3(at.X, at.Y, at.Z);
        return true;
    }

    /// <summary>Sets the machine at <paramref name="cell"/> to work recipe <paramref name="pick"/> of its kind
    /// (<see cref="MachineRecipes.For"/>, or <see cref="MachineRecipes.Auto"/>); false when the cell holds no machine or the
    /// pick is none of its recipes.</summary>
    internal bool ApplyPick((int X, int Y, int Z) cell, int pick) =>
        TargetAt(chunks, cell) == Target.Machine && world.Stations.Machines.Pick(cell, MachineManager.KindAt(chunks, cell), pick);

    /// <summary>
    /// Sets side <paramref name="face"/> of the pipe or machine at <paramref name="cell"/> to <paramref name="role"/>
    /// and, on a pipe, switches that side's connection on or off (<paramref name="connected"/>; ignored on a machine) and
    /// points it at port <paramref name="port"/> of the station against it (<see cref="SideRoles.AutoPort"/> for
    /// whichever fits; a machine's sides always work auto). False when the cell holds neither, the face is no side or the
    /// port is none a side may name.
    /// </summary>
    internal bool Apply((int X, int Y, int Z) cell, int face, SideRole role, bool connected, int port = SideRoles.AutoPort)
    {
        if ((uint)face >= SideRoles.Faces.Length || role > SideRole.Both || !SideRoles.IsPort(port)) return false;
        var target = TargetAt(chunks, cell);
        if (target == Target.None) return false;
        RolesFor(cell, target).Set(cell, face, role, target == Target.Pipe ? port : SideRoles.AutoPort);
        if (target != Target.Pipe || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state)) return true;
        var next = PipeShape.WithOff(state, face, !connected);
        if (next != state) writeState(new Vector3(cell.X, cell.Y, cell.Z), next);
        return true;
    }
}
