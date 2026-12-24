namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// What the terrain asks of one line (<see cref="RailPlans"/>): for each of its samples whether the cell under the bed
/// was open cave (<see cref="Open"/>: a trestle's deck, fenced), and for each timber frame how many cells a leg runs down
/// under the deck on its left and right before it meets the ground (-1 over rock, or over a gap too deep to reach).
/// </summary>
public sealed record RailPlan(bool[] Open, sbyte[] LegLeft, sbyte[] LegRight);
