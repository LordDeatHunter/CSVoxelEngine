using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>What a sandworm left lying on the sand. The number is what a client is sent, so a new kind goes last.</summary>
public enum SandwormPoolKind : byte
{
    /// <summary>Soft sand, which slows whoever wades in it.</summary>
    Quicksand,

    /// <summary>Its venom, which poisons whoever stands in it.</summary>
    Venom,
}

/// <summary>One pool a worm's glob left: its center on the sand, the seconds it has left and what it is of.</summary>
public readonly record struct QuicksandPool(Vector3 Center, float Left, SandwormPoolKind Kind = SandwormPoolKind.Quicksand)
{
    /// <summary>How much of it is there, 0..1: it soaks in over its last second.</summary>
    public float Strength => MathUtils.Clamp01(Left);

    /// <summary>How far it reaches from its center when it is all there.</summary>
    public float Radius => Kind == SandwormPoolKind.Venom ? SandwormStandConfig.PoolRadius : SandwormConfig.QuicksandRadius;
}
