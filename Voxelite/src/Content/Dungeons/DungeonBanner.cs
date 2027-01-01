using VoxelEngine.Data;

namespace VoxelEngine.Content.Dungeons;

/// <summary>How the HUD's dungeon strip shows a dungeon kind (the <c>banner</c> of its file): its name, the emblem
/// <c>assets/textures/ui/dungeons/&lt;Icon&gt;.png</c> and the color its name is written in.</summary>
public sealed record DungeonBanner(string Title, string Icon, Rgba Accent);
