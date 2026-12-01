using System.IO;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>
/// Item pipes (plans/TODO.md P-20): a pipe joins a pipe of its kind unless either switched that side off, reaches into
/// chests and machines and nothing else, and its boxes are its core and arms; a network moves items only out of a chest
/// behind a pulling side and into the chests behind its delivering sides; a cut side carries nothing; a machine's output
/// rides a pipe into a chest; and the side configuration's intent and the roles' snapshot read back what was written.
/// </summary>
public sealed class PipeTests
{
    public PipeTests() => TestContent.EnsureLoaded();

    private static ushort Pipe => ContentRegistry.RequireBlock("item_pipe").Id;
    private static ushort Chest => ContentRegistry.RequireBlock("wooden_chest").Id;
    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private const int West = 2;
    private const int East = 3;

    [Fact]
    public void APipeJoinsItsOwnKindUnlessEitherSideIsOffAndReachesOnlyIntoContainers()
    {
        Assert.True(PipeShape.ConnectsTo(PipeKind.Item, 0, East, Pipe, 0));
        Assert.False(PipeShape.ConnectsTo(PipeKind.Item, PipeShape.WithOff(0, East, true), East, Pipe, 0));
        Assert.False(PipeShape.ConnectsTo(PipeKind.Item, 0, East, Pipe, PipeShape.WithOff(0, West, true)));
        // Off on some other side of the neighbor changes nothing here
        Assert.True(PipeShape.ConnectsTo(PipeKind.Item, 0, East, Pipe, PipeShape.WithOff(0, East, true)));
        Assert.True(PipeShape.ConnectsTo(PipeKind.Item, 0, East, Chest, 0));
        Assert.True(PipeShape.ConnectsTo(PipeKind.Item, 0, East, ContentRegistry.RequireBlock("sawmill").Id, 2));
        Assert.False(PipeShape.ConnectsTo(PipeKind.Item, 0, East, Stone, 0));
        Assert.False(PipeShape.ConnectsTo(PipeKind.Item, 0, East, 0, 0));

        for (var mask = 0; mask < 64; mask++)
            Assert.Equal(1 + System.Numerics.BitOperations.PopCount((uint)mask), PipeShape.Boxes(mask).Length);
    }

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
    public void ACutSideCarriesNothing()
    {
        var line = ChestToChest();
        ChestTransfer.Place(line.Chest(2, 2, 4), Flint, 5);
        line.Pipes.Ports.Set((3, 2, 4), West, SideRole.Input);
        var (_, chunk) = (line.Chunks, line.Chunks.ChunkAt(4, 2, 4)!);
        chunk.SetBlockRaw(4, 2, 4, Pipe, PipeShape.WithOff(0, East, true));

        line.Run(3f);
        Assert.Equal(5, line.Chest(2, 2, 4).CountOf(Flint));
        Assert.Equal(0, line.Chest(6, 2, 4).CountOf(Flint));
    }

    [Fact]
    public void ASawmillsOutputRidesAPipeIntoAChest()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        const byte alongX = 2;
        chunk.SetBlockRaw(2, 2, 2, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        chunk.SetBlockRaw(3, 2, 2, ContentRegistry.RequireBlock("shaft").Id, alongX);
        chunk.SetBlockRaw(4, 2, 2, ContentRegistry.RequireBlock("sawmill").Id, alongX);
        chunk.SetBlockRaw(5, 2, 2, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        // South of the sawmill a pipe runs two cells to a chest
        chunk.SetBlockRaw(4, 2, 3, Pipe, 0);
        chunk.SetBlockRaw(4, 2, 4, Pipe, 0);
        chunk.SetBlockRaw(4, 2, 5, Chest, 0);
        var line = new Line { Chunks = manager };
        var recipe = ContentRegistry.SawRecipes[0];
        line.Machines.TryInsert((4, 2, 2), MachineKind.Saw, recipe.InputId, 1);

        line.Run(20f);
        Assert.Equal(recipe.ResultCount, line.Chest(4, 2, 5).CountOf(recipe.ResultId));
        Assert.Empty(line.Drops.Drops);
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

    [Fact]
    public void ASideConfigIntentWithAnUnknownRoleOrSideIsRefused()
    {
        var bad = new WorldIntent(NetIntentKind.SideConfig, Vector3.Zero, Vector3.UnitX, 1, 2, 3, HasCell: true, Slot: 6);
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, 1, bad);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(reader, out _));
    }
}
