using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Simulation;

/// <summary>
/// What a server tells its clients when a tree falls: the felled blocks (each where it stood, with its id and state),
/// the pivot it tips over and the horizontal direction it tips toward, so each client can run the same fall as a
/// cosmetic <see cref="TopplingTree"/> (see <see cref="Interaction.BlockEditor.MirrorFell"/>).
/// </summary>
public readonly record struct TreeFell(Vector3 Pivot, Vector3 Away, List<TopplingTree.FellBlock> Blocks);
