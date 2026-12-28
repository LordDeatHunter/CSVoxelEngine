using VoxelEngine.Player;
using VoxelEngine.Whips;

namespace VoxelEngine.DevStudio;

/// <summary>
/// How the previewed whip is held for one <see cref="PlayerPreviewState"/> step: its <paramref name="whip"/> numbers and the
/// <paramref name="hold"/> its lash leaves from. Returns false when the previewed item is no whip.
/// </summary>
public delegate bool WhipSampler(PlayerModel model, out WhipProfile whip, out WhipHold hold);
