using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Simulation.Smithing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>
/// Item pipes into stations (plans/TODO.md P-20): every station with an inventory has ports and takes a pipe's arm (a
/// multiblock's part the anchor's); a delivering end on the auto port puts an item into the first in-port that takes it,
/// one pointed at a port only into that one; a pulling end takes what waits at a station's out-port; and the port a side
/// works rides the station snapshot, the save and the wrench's intent.
/// </summary>
public sealed class StationPortTests
{
    public StationPortTests() => TestContent.EnsureLoaded();

    private static ushort Pipe => ContentRegistry.RequireBlock("item_pipe").Id;
    private static ushort Chest => ContentRegistry.RequireBlock("wooden_chest").Id;
    private const int West = 2;
    private const int East = 3;

    [Fact]
    public void EveryStationWithAnInventoryHasPortsAndTakesAPipesArm()
    {
        foreach (var type in BlockType.Types.Values.Where(t => t.Kiln != null || t.Bloomery != null || t.Tanning != null
                                                               || t.WorkStation != null || ContentRegistry.IsCastMold(t.Id)))
        {
            Assert.NotEmpty(StationPortCatalog.PortsOf(type.Id));
            Assert.True(PipeShape.IsPort(PipeKind.Item, type.Id), $"{type.Name} takes no item pipe");
        }
        // A kiln's part has its anchor's ports, and every kiln burns fuel and melts
        foreach (var kiln in BlockType.Types.Values.Where(t => t.Kiln != null))
        {
            Assert.Contains(StationPort.Fuel, StationPortCatalog.PortsOf(kiln.Id));
            Assert.Contains(StationPort.Melt, StationPortCatalog.PortsOf(kiln.Id));
            if (kiln.MultiblockPartId != 0)
                Assert.Equal(StationPortCatalog.PortsOf(kiln.Id), StationPortCatalog.PortsOf(kiln.MultiblockPartId));
        }
    }

    private sealed class Rig
    {
        public required ChunkManager Chunks;
        public readonly ChestManager Chests = new();
        public readonly KilnManager Kilns = new();
        public readonly CampfireManager Campfires = new();
        public readonly DropManager Drops = new();
        public PipeManager Pipes = null!;

        public ChestState Chest(int x, int y, int z) => Chests.Open(Chunks, x, y, z)!;

        public void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.1f)
            {
                Campfires.Update(0.1f, Chunks, Drops);
                Pipes.Update(0.1f, Chunks, Chests, new MachineManager(), Drops);
            }
        }
    }

    // A chest at x 2, three pipes at x 3..5 and the station at x 6, all at y 2, z 4; the chest's pipe side pulls
    private static Rig ChestToStation(string station)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        chunk.SetBlockRaw(2, 2, 4, Chest, 0);
        for (var x = 3; x <= 5; x++) chunk.SetBlockRaw(x, 2, 4, Pipe, 0);
        chunk.SetBlockRaw(6, 2, 4, ContentRegistry.RequireBlock(station).Id, 0);
        var rig = new Rig { Chunks = manager };
        rig.Pipes = new PipeManager(new StationPorts(rig.Kilns, new SmithingStations(), rig.Campfires, new QuernManager(),
            new CastingManager()));
        return rig;
    }

    private static ushort Coal => ContentRegistry.RequireItem("coal").Id;

    [Fact]
    public void OnAutoAFuelGoesIntoTheHearthAndAPortPickedElsewhereTakesNone()
    {
        var rig = ChestToStation("stone_furnace");
        var furnace = ContentRegistry.RequireBlock("stone_furnace");
        rig.Kilns.Ensure(new Vector3(6, 2, 4), 0, furnace.Id);
        var ports = StationPortCatalog.PortsOf(furnace.Id);
        var melt = ports.ToList().IndexOf(StationPort.Melt);
        rig.Pipes.Ports.Set((3, 2, 4), West, SideRole.Input);
        // Pointed at the furnace's melt port, coal goes nowhere: it melts into nothing
        rig.Pipes.Ports.Set((5, 2, 4), East, SideRole.Output, melt);
        ChestTransfer.Place(rig.Chest(2, 2, 4), Coal, 3);
        rig.Run(3f);
        Assert.Equal(0, rig.Kilns.StateAt(6, 2, 4)!.Fuel);
        Assert.Equal(3, rig.Chest(2, 2, 4).CountOf(Coal));

        // On auto it finds the hearth
        rig.Pipes.Ports.Set((5, 2, 4), East, SideRole.Output, SideRoles.AutoPort);
        rig.Run(3f);
        Assert.Equal(3, rig.Kilns.StateAt(6, 2, 4)!.Fuel);
        Assert.Equal(0, rig.Chest(2, 2, 4).CountOf(Coal));
    }

    [Fact]
    public void APullingEndTakesWhatACampfireCookedIntoAChest()
    {
        var rig = ChestToStation("branch_pile");
        var recipe = ContentRegistry.CookRecipes[0];
        Assert.True(rig.Campfires.Ignite(6, 2, 4));
        // The chest's side delivers (the default); the campfire's side pulls
        rig.Pipes.Ports.Set((5, 2, 4), East, SideRole.Input);
        // The campfire's side pulls, so the raw food goes on by hand
        Assert.True(rig.Campfires.TryPlaceFood(6, 2, 4, recipe.InputId));
        rig.Run(recipe.CookSeconds + 2f);
        Assert.Equal(recipe.ResultCount, rig.Chest(2, 2, 4).CountOf(recipe.ResultId));
        Assert.DoesNotContain(rig.Drops.Drops, d => d.BlockId == recipe.ResultId);
    }

    [Fact]
    public void ASidesPortRidesTheSnapshotTheSaveAndTheIntent()
    {
        var roles = new SideRoles(SideRoles.PipeDefault);
        roles.Set((1, 2, 3), East, SideRole.Input, 2);
        using (var writer = new PacketWriter(NetMessage.StationState))
        {
            roles.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            var mirror = new SideRoles(SideRoles.PipeDefault);
            mirror.ReadNet(reader);
            Assert.Equal((SideRole.Input, 2), (mirror.RoleOf((1, 2, 3), East), mirror.PortOf((1, 2, 3), East)));
            Assert.Equal(SideRoles.AutoPort, mirror.PortOf((1, 2, 3), West));
        }

        var restored = new SideRoles(SideRoles.PipeDefault);
        Assert.Equal(0, restored.Restore(roles.Capture()));
        Assert.Equal(2, restored.PortOf((1, 2, 3), East));

        var intent = WorldIntent.SideConfig(Vector3.Zero, Vector3.UnitX, new Vector3(1, 2, 3), East, SideRole.Input,
            connected: true, port: 2);
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, 3, intent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            Assert.Equal(2, WorldIntentCodec.Read(reader, out _).SidePort);
        }
    }
}
