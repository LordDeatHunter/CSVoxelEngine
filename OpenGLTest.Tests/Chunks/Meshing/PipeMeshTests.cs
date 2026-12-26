using System;
using System.Linq;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// A pipe arm's end in the chunk mesh (<see cref="PipeEmitter"/>): an arm into a container or a fluid is closed by an end
/// cap, so its hollow inside never shows, while two joined pipes meet with no wall between them; in all six directions and
/// for every pipe kind.
/// </summary>
public sealed class PipeMeshTests
{
    private const int Cell = 8;

    public PipeMeshTests() => TestContent.EnsureLoaded();

    // Quads of the pipe at the chunk's middle cell facing dir out of the plane its cell shares with the neighbor there
    private static int EndQuads(ushort pipe, ushort neighbor, int dir)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var normal = Chunk.CubeFaces[dir].normal;
        chunk.SetBlockRaw(Cell, Cell, Cell, pipe, 0);
        chunk.SetBlockRaw(Cell + (int)normal.X, Cell + (int)normal.Y, Cell + (int)normal.Z, neighbor, 0);
        var mesh = chunk.GenerateMeshData(manager)!;
        var axis = normal.X != 0 ? 0 : normal.Y != 0 ? 1 : 2;
        var plane = Cell + 0.5f + 0.5f * normal[axis];
        return mesh.Vertices.Concat(mesh.TranslucentVertices)
            .Count(v => v.Normal == dir && MathF.Abs(((v.Position[axis] % 16) + 16) % 16 - plane) < 1e-3f) / 4;
    }

    [Theory]
    [InlineData("item_pipe", "quern")]
    [InlineData("fluid_pipe", "water")]
    [InlineData("gas_pipe", "boiler_part")]
    public void AnArmIntoAContainerOrFluidIsCappedButTwoJoinedPipesAreNot(string pipeName, string portName)
    {
        var pipe = ContentRegistry.RequireBlock(pipeName).Id;
        var port = ContentRegistry.RequireBlock(portName).Id;
        Assert.True(PipeShape.IsPort(PipeShape.KindOf(pipe), port));
        for (var dir = 0; dir < PipeShape.Directions; dir++)
        {
            Assert.True(EndQuads(pipe, port, dir) == 1, $"{pipeName} arm toward {dir} into {portName} has no end cap");
            Assert.True(EndQuads(pipe, pipe, dir) == 0, $"{pipeName} joined toward {dir} walls its neighbor off");
        }
    }
}
