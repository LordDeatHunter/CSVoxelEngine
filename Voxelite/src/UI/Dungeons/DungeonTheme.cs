using VoxelEngine.Data;

namespace VoxelEngine.UI.Dungeons;

/// <summary>How the strip is dressed for one dungeon: its name, its emblem
/// (<c>assets/textures/ui/dungeons/&lt;Icon&gt;.png</c>), the color of the name and the panel's bar, and its boss's face.</summary>
public sealed record DungeonTheme(string Key, string Title, string Icon, Rgba Accent, DungeonBossFace? Boss = null);
