using System.Numerics;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>One blow the pharaoh's fight landed, for the manager to bill.</summary>
/// <param name="Target">Who it lands on.</param>
/// <param name="Damage">Its raw damage.</param>
/// <param name="Kind">How it can be turned.</param>
/// <param name="From">Where it comes from: the target is thrown away from here, and one that drags has it behind them.</param>
/// <param name="Speed">The speed it throws at.</param>
/// <param name="Lift">The upward speed it throws at.</param>
/// <param name="Curse">The scale of the pharaoh's curse a landed one leaves; 0 for none.</param>
/// <param name="Slowness">The scale of the slowness a landed one leaves; 0 for none.</param>
internal readonly record struct PharaohBlow(IMobTarget Target, int Damage, HitKind Kind, Vector3 From, float Speed, float Lift,
    float Curse, float Slowness);
