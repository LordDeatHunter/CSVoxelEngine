using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's side of the machine screens: which machine each player looks into, and its <see cref="MachineReport"/> to that
/// player at once and then whenever it changed, checked every <see cref="MachineConfig.ReportSeconds"/>. Nobody looking costs
/// nothing. Main thread only.
/// </summary>
internal sealed class MachineSessions(ServerState state)
{
    private double _untilReport;

    /// <summary>A player opened a machine's screen, or closed it.</summary>
    internal void OnWatch(ClientConnection client, PacketReader reader)
    {
        var cell = MachineReportCodec.ReadWatch(reader);
        if (!state.Players.TryGetValue(client.Id, out var player)) return;
        player.WatchedMachine = cell;
        player.MachineReportSent = null;
        Send(player, client);
    }

    /// <summary>Once a pump.</summary>
    internal void Tick(double deltaTime)
    {
        _untilReport -= deltaTime;
        if (_untilReport > 0) return;
        _untilReport = MachineConfig.ReportSeconds;
        foreach (var player in state.PlayerList)
            if (player.WatchedMachine != null && state.Clients.TryGetValue(player.Id, out var client)) Send(player, client);
    }

    private void Send(ServerPlayer player, ClientConnection client)
    {
        var chunks = state.World.GetChunkManager();
        if (player.IsDead || player.WatchedMachine is not { } cell
            || Vector3.Distance(player.Position, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f)) > World.InteractionReach + 2f
            || SideConfigInteraction.TargetAt(chunks, cell) != SideConfigInteraction.Target.Machine
            || !SideConfigInteraction.MayConfigure(player.Inventory.HeldItem, chunks, cell))
            return;
        using var writer = new PacketWriter(NetMessage.MachineReport);
        MachineReportCodec.Write(writer, MachineReport.Of(cell, state.World.Stations.Machines, chunks, state.World.Stations.Chests));
        var payload = writer.ToArray();
        if (player.MachineReportSent.AsSpan().SequenceEqual(payload)) return;
        player.MachineReportSent = payload;
        client.Send(payload);
    }
}
