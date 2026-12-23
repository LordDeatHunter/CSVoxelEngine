using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Rendering.Actors;

/// <summary>What the part pass poses the moving parts by (<see cref="PowerPartPasses"/>): the chunks whose meshes
/// recorded a cell with parts (<see cref="ChunkManager.PartChunks"/>), the power networks for each cell's turn and the
/// machines' shown work cycles.</summary>
internal readonly record struct PowerPartScene(IReadOnlyList<Chunk> Chunks, PowerManager Power, MachineMotion Motion);
