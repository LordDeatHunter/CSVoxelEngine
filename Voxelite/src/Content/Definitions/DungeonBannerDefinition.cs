namespace VoxelEngine.Content.Definitions;

/// <summary>The <c>banner</c> of a dungeon file: how the HUD's dungeon strip shows it.</summary>
public sealed class DungeonBannerDefinition
{
    /// <summary>The dungeon's name.</summary>
    public string? Title { get; set; }

    /// <summary>Its emblem, <c>assets/textures/ui/dungeons/&lt;icon&gt;.png</c>.</summary>
    public string? Icon { get; set; }

    /// <summary>The color its name is written in, sRGB [r, g, b] in 0..255.</summary>
    public int[]? Color { get; set; }
}
