using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// <c>LeafStyle.Fancy</c> is process-wide and every chunk mesh build reads it, so the tests that flip
/// it run alone, after the parallel collections, and put it back to fancy when they finish.
/// </summary>
[CollectionDefinition("Leaf style", DisableParallelization = true)]
public sealed class LeafStyleCollection;
