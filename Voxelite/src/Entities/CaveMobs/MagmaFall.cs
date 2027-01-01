using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>One boulder or bomb a <see cref="MagmaFight"/> set flying toward a mark: the mark it comes down on
/// (<paramref name="MarkId"/>), where it leaves from and lands, how long until it leaves and how long it flies, and
/// whether it is a lobbed bomb rather than a boulder. It only shows the fall: the mark's strike does the damage.</summary>
internal readonly record struct MagmaFall(int MarkId, Vector3 From, Vector3 To, float Delay, float Flight, bool Bomb);
