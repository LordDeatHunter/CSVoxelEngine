using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// <c>GameSettings</c> is process-wide static state: the tests that write it (load and save round trips, presets,
/// the settings rows) run alone, after the parallel collections, and reset it to the factory defaults when they finish.
/// </summary>
[CollectionDefinition("Game settings", DisableParallelization = true)]
public sealed class GameSettingsCollection;
