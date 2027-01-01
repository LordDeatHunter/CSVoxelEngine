namespace VoxelEngine.Settings;

/// <summary>
/// The Plants Move Away option's levels (<see cref="GraphicsOptions.FloraPush"/>): whose bodies push the plants aside,
/// each level adding to the one before it.
/// </summary>
public static class FloraPushLevels
{
    public const int Disabled = 0;
    public const int PlayerOnly = 1;
    public const int AllPlayers = 2;
    public const int AllMobs = 3;

    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = ["Disabled", "Player Only", "All Players", "All Mobs"];
}
