using System.Collections.Generic;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Dungeons.Readouts;

namespace VoxelEngine.UI.Dungeons;

/// <summary>Every dungeon's <see cref="DungeonTheme"/>: the ones worldgen builds in code here, the room-set dungeons' from
/// the <c>banner</c> of their files.</summary>
public static class DungeonThemes
{
    private static readonly DungeonTheme[] BuiltIn =
    [
        new(DungeonThemeKeys.Tower, "Battle Tower", "battle_tower", new Rgba(214, 206, 176), DungeonBossFace.SkeletonKing),
        new(DungeonThemeKeys.Pyramid, "Desert Pyramid", "desert_pyramid", new Rgba(240, 196, 98), DungeonBossFace.Pharaoh),
        new(DungeonThemeKeys.Volcano, "Volcano", "volcano", new Rgba(255, 132, 72), DungeonBossFace.MagmaElemental),
        new(DungeonThemeKeys.Garden, "Lost Garden", "lost_garden", new Rgba(164, 212, 108), DungeonBossFace.GardenGuardian),
        new(DungeonThemeKeys.Den, "Spider Den", "spider_den", new Rgba(204, 172, 224), DungeonBossFace.Broodmother),
        new(DungeonThemeKeys.Igloo, "Igloo", "igloo", new Rgba(160, 212, 244)),
    ];

    /// <summary>Every theme there is.</summary>
    public static IEnumerable<DungeonTheme> All
    {
        get
        {
            foreach (var theme in BuiltIn) yield return theme;
            foreach (var spec in DungeonRegistry.All)
                if (spec.Banner is { } banner) yield return new DungeonTheme(spec.Name, banner.Title, banner.Icon, banner.Accent);
        }
    }

    /// <summary>The theme of a readout's dungeon, or null for one this game does not know.</summary>
    public static DungeonTheme? Find(string key)
    {
        foreach (var theme in All)
            if (theme.Key == key) return theme;
        return null;
    }
}
