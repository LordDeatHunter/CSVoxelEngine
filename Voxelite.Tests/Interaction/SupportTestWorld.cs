using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Data;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A headless server-mode <see cref="World"/> over a flat stone plateau, for edit tests that need
/// the real placement and break paths (support pops, wall mounting) without waiting on worldgen.
/// One connected survival player stands on the plateau and acts through its own
/// <see cref="PlayerContext"/>, exactly as a server replays a client's intents; <see cref="Load"/>
/// streams the chunks a test edits in synchronously. The world is never updated and streams around no focus, so
/// nothing generates, unloads, ticks or spawns underneath a test.
/// </summary>
internal sealed class SupportTestWorld : IDisposable
{
    // How far above worldgen's tallest column the plateau stands, so no cave or tree reaches it
    private const int PlateauLift = 24;

    /// <param name="biome">The biome of the plateau's columns (the climate tests stand on a cold one).</param>
    public SupportTestWorld(Biome biome = Biome.Desert, float warmth = 0.95f, float wetness = 0.05f)
    {
        Stone = ContentRegistry.RequireBlock("stone").Id;
        var tallest = int.MinValue;
        for (var cx = -1; cx <= 1; cx++)
        for (var cz = -1; cz <= 1; cz++)
            tallest = Math.Max(tallest, ColumnCache.Get(cx, cz).MaxHeight);
        Top = tallest + PlateauLift;

        var source = new FlatWorldSource(-1, 1, -1, 1, Top, Stone, biome, warmth, wetness);
        var eye = new Vector3(8.5f, Top + 1 + Camera.EyeHeight, 8.5f);
        World = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true,
            spawn: eye, worldSource: source);
        Manager = World.GetChunkManager();
        Player = new ServerPlayer(1, "Builder", eye);
        World.ServerPlayers = [Player];
        // The world is never updated, so its generation workers would only fill the whole load sphere round the
        // eye in the background, on CPU the rest of the suite needs, and could claim a chunk Load then has to wait
        // for; with no focus they stay idle and Load generates every chunk a test needs on the test's own thread
        World.Streaming.Focus.SetEyes([]);
    }

    public World World { get; }
    public ChunkManager Manager { get; }
    public ServerPlayer Player { get; }

    /// <summary>World y of the plateau's top cell; every cell above it starts as air.</summary>
    public int Top { get; }

    public ushort Stone { get; }

    /// <summary>Streams in the chunk holding the cell and its six face neighbors.</summary>
    public void Load(int x, int y, int z)
    {
        var center = VoxelCoords.ChunkPosOf(x, y, z);
        Manager.QueueChunk(center);
        foreach (var offset in Vector3Directions.CardinalDirections)
            Manager.QueueChunk(center + offset);

        // A generation worker may already be building one of them, which QueueChunk then skips
        var sw = Stopwatch.StartNew();
        while (!AllLoaded() && sw.Elapsed.TotalSeconds < 20)
            Thread.Sleep(1);
        Assert.True(AllLoaded(), $"the chunks around ({x}, {y}, {z}) never loaded");

        bool AllLoaded()
        {
            if (Manager.ChunkAt(x, y, z) == null) return false;
            foreach (var offset in Vector3Directions.CardinalDirections)
            {
                var p = (center + offset) * Chunk.Size;
                if (Manager.ChunkAt((int)p.X, (int)p.Y, (int)p.Z) == null) return false;
            }
            return true;
        }
    }

    /// <summary>Writes one cell raw, as a test's setup.</summary>
    public void Set(int x, int y, int z, ushort id, byte state = 0)
    {
        var chunk = Manager.ChunkAt(x, y, z) ?? throw new InvalidOperationException($"({x}, {y}, {z}) is not loaded");
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk.SetBlockRaw(lx, ly, lz, id, state);
    }

    public ushort IdAt(int x, int y, int z) => Manager.GetBlockGlobal(x, y, z);

    public byte StateAt(int x, int y, int z) => Manager.GetStateGlobal(x, y, z);

    /// <summary>Gives the player one <paramref name="id"/>, puts it in hand and places it against the
    /// face of <paramref name="hitCell"/> with outward normal <paramref name="normal"/>.</summary>
    public bool Place(ushort id, Vector3 hitCell, Vector3 normal)
    {
        Player.Inventory.Add(id);
        Assert.True(Player.Inventory.PickBlock(id));
        return World.Actions.TryPlaceSelectedBlockAt(Player.Context, hitCell, normal);
    }

    /// <summary>Breaks the cell for the player, with everything a break sets off.</summary>
    public bool Break(int x, int y, int z) => World.Actions.BreakBlockFor(Player.Context, new Vector3(x, y, z));

    public void Dispose() => World.SaveAndDispose();
}
