namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// Where a statue stands in a garden and how it was carved, in the garden's own frame (<see cref="GardenSite.ToLocal"/>):
/// a pure function of the site, like every cell of it. What players and puzzles change afterwards lives in
/// <see cref="Simulation.Garden.GardenStatues"/>.
/// </summary>
/// <param name="U">The column it stands in.</param>
/// <param name="V">The column it stands in.</param>
/// <param name="Y">The world row of its lower cell, the one over the floor.</param>
/// <param name="Yaw">The way its body faces, radians, 0 toward -v like a camera's toward -z (<see cref="StatueBody"/>).</param>
/// <param name="HeadYaw">How far its head is turned from its body, radians, positive to its left.</param>
/// <param name="HeadPitch">How far its head is lifted, radians, negative looking down.</param>
/// <param name="Holds">Whether its arms are held out with cupped hands, which take an item.</param>
/// <param name="Sign">The sign on its plinth.</param>
public sealed record GardenStatueSpot(int U, int V, int Y, float Yaw, float HeadYaw = 0f, float HeadPitch = 0f,
    bool Holds = false, StatueSign Sign = StatueSign.None);
