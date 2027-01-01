using VoxelEngine.Chunks;
using VoxelEngine.Weather;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// What a moment is read from, GL-free: the world's cells (their light, fluids and stored climate), the lighting clock
/// and the global weather at it. The authoritative world and a client's mirror hold all three, so both read the same
/// moments; the authoritative one decides.
/// </summary>
public readonly record struct MomentScene(ChunkManager Chunks, double Time, WeatherState Weather);
