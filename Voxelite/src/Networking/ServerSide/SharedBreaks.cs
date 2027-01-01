using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Interaction;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// Adds up what the players deal to a block: each hit the server's clock lands for a break in progress
/// (<see cref="BreakProgress"/>) is kept on the block (<see cref="MinedDamage"/>), counts toward every other player's
/// break of the same block and is told to the others, whose clients show it and count on from it. The hitting player's own
/// client predicted the hit, so it hears nothing until its break ends. A wide trunk's row takes every hit together
/// (<see cref="ChopRow"/>) and is told of in one frame. Main thread only.
/// </summary>
internal sealed class SharedBreaks(ServerState state)
{
    private ChunkManager Chunks => state.World.GetChunkManager();

    /// <summary>One hit of <paramref name="player"/>'s break in progress has landed.</summary>
    internal void Landed(ServerPlayer player)
    {
        var breaking = player.Breaking;
        if (breaking.HitDamage <= 0f) return;
        var (x, y, z) = breaking.Cell;
        if (!Chunks.TryGetCell(x, y, z, out var id, out _) || id != breaking.BlockId || Chunks.IsUnbreakableAt(id, x, y, z))
            return;

        state.World.Landmarks.WaspNests?.Hit(new Vector3(x, y, z), id, player.Context.Eye);
        foreach (var other in state.PlayerList)
            if (other != player && (other.Breaking.IsOn(x, y, z) || InRow(breaking.Row, other.Breaking)))
                other.Breaking.AddPrior(breaking.HitDamage);
        Keep((x, y, z), breaking.Row, breaking.DamageDealt, breaking.Face, breaking.HitDamage, player.Id);
    }

    /// <summary>A break of the cell ended short of breaking it, leaving it with <paramref name="kept"/> damage in all:
    /// every client hears it, the one that was mining included. The rest of its row keeps the same hits.</summary>
    internal void Ended(int x, int y, int z, float kept, BreakProgress ended) =>
        Keep((x, y, z), ended.Row, kept, ended.Face, hit: 0f, exceptPlayer: 0);

    /// <summary>
    /// <paramref name="player"/>'s break of <paramref name="target"/> is good and about to happen: the rest of its row comes
    /// down with it, and every client, whose own copy predicted none of it, hears what a block that stays has taken.
    /// </summary>
    internal void TakeRowDown(ServerPlayer player, Vector3 target)
    {
        var breaking = player.Breaking;
        if (breaking.Row.Count == 0) return;
        var id = breaking.BlockId;
        ChopRow.TakeDown(state.World, player.Context, breaking.Row, target, BiteOf(breaking.Face));
        var standing = new List<BlockDamageCodec.Cell>();
        AddRow(standing, breaking.Row, id, hit: 0f);
        Send(standing, exceptPlayer: 0);
    }

    private static bool InRow(IReadOnlyList<(int X, int Y, int Z)> row, BreakProgress other)
    {
        foreach (var (x, y, z) in row)
            if (other.IsOn(x, y, z)) return true;
        return false;
    }

    private static int BiteOf(int face) => face < 0 ? WoodDamage.NoFace : face;

    private void Keep((int X, int Y, int Z) cell, IReadOnlyList<(int X, int Y, int Z)> row, float damage, int face, float hit,
        int exceptPlayer)
    {
        var (x, y, z) = cell;
        if (!Chunks.TryGetCell(x, y, z, out var id, out var cellState) || id == 0) return;
        var bite = BiteOf(face);
        // The row takes what the mined block just gained, whatever each of them had before
        var gained = MathF.Max(0f, damage - MinedDamage.Of(Chunks, x, y, z, id, cellState));
        ChopRow.Deal(Chunks, row, id, gained, bite);
        MinedDamage.Keep(Chunks, x, y, z, id, cellState, damage, bite);
        var wood = MinedDamage.IsNaturalWood(id, cellState);
        // The bite stays on the side the first hit landed on, whoever hits it now
        if (wood && Chunks.ChopDamage.TryGet(x, y, z, out var stored)) bite = stored.Face;
        var cells = new List<BlockDamageCodec.Cell> { new(x, y, z, damage, bite, hit, wood) };
        AddRow(cells, row, id, hit);
        Send(cells, exceptPlayer);
    }

    // What each block of the row still standing has taken by now
    private void AddRow(List<BlockDamageCodec.Cell> cells, IReadOnlyList<(int X, int Y, int Z)> row, ushort id, float hit)
    {
        foreach (var cell in row)
            if (ChopRow.Holds(Chunks, cell, id, out _) && Chunks.ChopDamage.TryGet(cell.X, cell.Y, cell.Z, out var stored))
                cells.Add(new BlockDamageCodec.Cell(cell.X, cell.Y, cell.Z, stored.Damage, stored.Face, hit, Wood: true));
    }

    private void Send(List<BlockDamageCodec.Cell> cells, int exceptPlayer)
    {
        if (cells.Count == 0) return;
        using var writer = new PacketWriter(NetMessage.BlockDamage);
        BlockDamageCodec.Write(writer, cells);
        state.Broadcast(writer.ToArray(), exceptPlayer);
    }
}
