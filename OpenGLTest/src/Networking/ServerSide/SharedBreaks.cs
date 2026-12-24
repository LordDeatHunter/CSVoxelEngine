using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Interaction;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// Adds up what the players deal to a block: each hit the server's clock lands for a break in progress
/// (<see cref="BreakProgress"/>) is kept on the block (<see cref="MinedDamage"/>), counts toward every other player's
/// break of the same block and is told to the others, whose clients show it and count on from it. The hitting player's own
/// client predicted the hit, so it hears nothing until its break ends. Main thread only.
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

        foreach (var other in state.PlayerList)
            if (other != player && other.Breaking.IsOn(x, y, z))
                other.Breaking.AddPrior(breaking.HitDamage);
        Keep(x, y, z, breaking.DamageDealt, breaking.Face, breaking.HitDamage, player.Id);
    }

    /// <summary>A break of the cell ended short of breaking it, leaving it with <paramref name="kept"/> damage in all:
    /// every client hears it, the one that was mining included.</summary>
    internal void Ended(int x, int y, int z, float kept, int face) => Keep(x, y, z, kept, face, hit: 0f, exceptPlayer: 0);

    private void Keep(int x, int y, int z, float damage, int face, float hit, int exceptPlayer)
    {
        if (!Chunks.TryGetCell(x, y, z, out var id, out var cellState) || id == 0) return;
        var bite = face < 0 ? WoodDamage.NoFace : face;
        MinedDamage.Keep(Chunks, x, y, z, id, cellState, damage, bite);
        var wood = MinedDamage.IsNaturalWood(id, cellState);
        // The bite stays on the side the first hit landed on, whoever hits it now
        if (wood && Chunks.ChopDamage.TryGet(x, y, z, out var stored)) bite = stored.Face;
        using var writer = new PacketWriter(NetMessage.BlockDamage);
        BlockDamageCodec.Write(writer, [new BlockDamageCodec.Cell(x, y, z, damage, bite, hit, wood)]);
        state.Broadcast(writer.ToArray(), exceptPlayer);
    }
}
