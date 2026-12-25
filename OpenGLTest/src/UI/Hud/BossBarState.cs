using System.Collections.Generic;

namespace VoxelEngine.UI.Hud;

/// <summary>What the boss bar draws for one frame: the boss's display name, its remaining health share (0..1) and, for a
/// boss with several pools, the share left in each (<see cref="Entities.Mob.BossBarParts"/>).</summary>
public readonly record struct BossBarState(string Name, float Share, IReadOnlyList<float>? Parts = null);
