using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Rendering.Actors;

/// <summary>What the part pass poses the moving parts by (<see cref="PowerPartPasses"/>): the chunks whose meshes
/// recorded a cell with parts (<see cref="ChunkManager.PartChunks"/>), the power networks for each cell's turn, the
/// machines' shown work cycles, and the stations a hand or a shaft turns (a spinning wheel, a loom).</summary>
internal readonly record struct PowerPartScene(IReadOnlyList<Chunk> Chunks, PowerManager Power, MachineMotion Motion,
    QuernManager Stations);
