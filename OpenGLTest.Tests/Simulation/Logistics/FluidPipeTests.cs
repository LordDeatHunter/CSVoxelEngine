using System.Numerics;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.Logistics;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>Fluid pipes (plans/TODO.md P-20).</summary>
public sealed class FluidPipeTests
{
    public FluidPipeTests() => TestContent.EnsureLoaded();

    private static ushort FluidPipe => ContentRegistry.RequireBlock("fluid_pipe").Id;
    private static ushort Outlet => ContentRegistry.RequireBlock("fluid_outlet").Id;
    private static ushort Water => ContentRegistry.RequireBlock("water").Id;
    private const int West = 2;

    private sealed class Rig
    {
        public required ChunkManager Chunks;
        public required Chunk Chunk;
        public readonly FluidPipeManager Pipes = new();
        public readonly TanningVatManager Vats = new();

        public void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.1f)
                Pipes.Update(0.1f, Chunks, Vats, Scoop, Pour);
        }

        private bool Scoop(Vector3 cell)
        {
            Chunk.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, 0, 0);
            return true;
        }

        private bool Pour(Vector3 cell, ushort fluid)
        {
            Chunk.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, fluid, FluidState.Source);
            return true;
        }
    }

    // A water source at x 2, fluid pipes at x 3 and 4, and at x 5 an outlet over air (all at y 4, z 4)
    private static Rig WaterToOutlet()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        chunk.SetBlockRaw(2, 4, 4, Water, FluidState.Source);
        chunk.SetBlockRaw(3, 4, 4, FluidPipe, 0);
        chunk.SetBlockRaw(4, 4, 4, FluidPipe, 0);
        chunk.SetBlockRaw(5, 4, 4, Outlet, 0);
        chunk.SetBlockRaw(5, 3, 4, 0, 0);
        return new Rig { Chunks = manager, Chunk = chunk };
    }

    [Fact]
    public void ADryVatFillsWithTheWaterAPipeBringsIt()
    {
        var rig = WaterToOutlet();
        var vat = ContentRegistry.RequireBlock("tanning_vat").Id;
        rig.Chunk.SetBlockRaw(5, 4, 4, vat, 0);
        rig.Pipes.Ports.Set((3, 4, 4), West, SideRole.Input);

        rig.Run(PipeConfig.FluidTransferSeconds + 0.2f);
        Assert.True(rig.Vats.StateAt(5, 4, 4)?.Water);
        Assert.Equal(0, rig.Chunks.GetBlockGlobal(2, 4, 4));
    }
}
