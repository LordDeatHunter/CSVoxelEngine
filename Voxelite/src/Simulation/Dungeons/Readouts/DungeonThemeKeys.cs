namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>The keys of the dungeons worldgen builds in code; a room-set dungeon's key is its own name
/// (<see cref="Content.Dungeons.DungeonSpec.Name"/>). A readout names its dungeon by it, and the strip looks up how that
/// one is dressed (<c>DungeonThemes</c>).</summary>
public static class DungeonThemeKeys
{
    public const string Tower = "battle_tower";
    public const string Pyramid = "desert_pyramid";
    public const string Volcano = "volcano_dungeon";
    public const string Garden = "lost_garden";
    public const string Den = "spider_den";
    public const string Igloo = "igloo";
}
