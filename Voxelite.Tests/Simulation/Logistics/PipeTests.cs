using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>Item pipes (plans/TODO.md P-20).</summary>
public sealed class PipeTests
{
    public PipeTests() => TestContent.EnsureLoaded();

    private static ushort Pipe => ContentRegistry.RequireBlock("item_pipe").Id;
    private static ushort Chest => ContentRegistry.RequireBlock("wooden_chest").Id;
    private const int West = 2;
    private const int East = 3;

    private sealed class Line
    {
        public required ChunkManager Chunks;
        public readonly ChestManager Chests = new();
        public readonly MachineManager Machines = new();
        public readonly PipeManager Pipes = new();
        public readonly PowerManager Power = new();
        public readonly DropManager Drops = new();

        public ChestState Chest(int x, int y, int z) => Chests.Open(Chunks, x, y, z)!;

        public void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.1f)
            {
                if (t % 1f < 0.1f)
                {
                    Power.Crank(Chunks, (2, 2, 2));
                    Power.Crank(Chunks, (5, 2, 2));
                }
                Power.Update(0.1f, Chunks, authoritative: true);
                Machines.Update(0.1f, Chunks, Power, Drops, Chests, Pipes, (_, _) => false);
                Pipes.Update(0.1f, Chunks, Chests, Machines, new DropManager());
            }
        }
    }

    // A chest at x 2, three pipes at x 3..5 and a chest at x 6, all at y 2, z 4
    private static Line ChestToChest()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        chunk.SetBlockRaw(2, 2, 4, Chest, 0);
        for (var x = 3; x <= 5; x++) chunk.SetBlockRaw(x, 2, 4, Pipe, 0);
        chunk.SetBlockRaw(6, 2, 4, Chest, 0);
        return new Line { Chunks = manager };
    }

    private static ushort Flint => ContentRegistry.RequireItem("flint").Id;

    [Fact]
    public void ANetworkMovesItemsOnlyOutOfAChestBehindAPullingSide()
    {
        var line = ChestToChest();
        ChestTransfer.Place(line.Chest(2, 2, 4), Flint, 20);
        // Both ends deliver by default: nothing leaves either chest
        line.Run(3f);
        Assert.Equal(20, line.Chest(2, 2, 4).CountOf(Flint));

        line.Pipes.Ports.Set((3, 2, 4), West, SideRole.Input);
        line.Run(5f);
        Assert.Equal(0, line.Chest(2, 2, 4).CountOf(Flint));
        Assert.Equal(20, line.Chest(6, 2, 4).CountOf(Flint));
    }

    [Fact]
    public void TheSideConfigIntentAndTheRolesSnapshotReadBackWhatWasWritten()
    {
        var intent = WorldIntent.SideConfig(Vector3.Zero, Vector3.UnitX, new Vector3(3, -4, 5), East, SideRole.Both,
            connected: false);
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, 7, intent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            var read = WorldIntentCodec.Read(reader, out var seq);
            Assert.Equal(7, seq);
            Assert.Equal((3, -4, 5, East, SideRole.Both, false),
                (read.X, read.Y, read.Z, read.Slot, read.SideRole, read.SideConnected));
        }

        var roles = new SideRoles(SideRoles.PipeDefault);
        roles.Set((1, 2, 3), West, SideRole.Input);
        var mirror = new SideRoles(SideRoles.PipeDefault);
        using (var writer = new PacketWriter(NetMessage.StationState))
        {
            roles.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ReadNet(reader);
        }
        Assert.Equal(SideRole.Input, mirror.RoleOf((1, 2, 3), West));
        Assert.Equal(SideRole.Output, mirror.RoleOf((1, 2, 3), East));
    }
}
