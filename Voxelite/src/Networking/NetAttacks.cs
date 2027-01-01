using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Networking;

/// <summary>
/// What each <see cref="NetAttackKind"/> stands for, in one place: the attack pattern the held item
/// must declare for it, the sword swing it names, and the cosmetic <see cref="NetPlayerAction"/>
/// the server rebroadcasts it as. GL-free, shared by the client's attack loop, the server's replay
/// and the tests.
/// </summary>
public static class NetAttacks
{
    /// <summary>The last kind a reader accepts; anything past it is unknown.</summary>
    public const NetAttackKind Last = NetAttackKind.WhipLash;

    /// <summary>The attack pattern a held item must declare for a swing of <paramref name="kind"/> to be legal.</summary>
    public static AttackPattern PatternOf(NetAttackKind kind) => kind switch
    {
        NetAttackKind.Slice or NetAttackKind.SliceReturn => AttackPattern.Slice,
        NetAttackKind.SwordCut or NetAttackKind.SwordBackCut or NetAttackKind.SwordChop
            or NetAttackKind.SwordHeavy => AttackPattern.Sword,
        NetAttackKind.ScytheReap => AttackPattern.Scythe,
        NetAttackKind.WhipLash => AttackPattern.Whip,
        _ => AttackPattern.Punch,
    };

    /// <summary>Whether <paramref name="kind"/> is one of the sword's swings.</summary>
    public static bool IsSword(NetAttackKind kind) => PatternOf(kind) == AttackPattern.Sword;

    /// <summary>Whether <paramref name="kind"/> names a blade swing (<see cref="SwordSwingOf"/>): one of the sword's, or
    /// the scythe's sweep.</summary>
    public static bool IsSwing(NetAttackKind kind) => IsSword(kind) || kind == NetAttackKind.ScytheReap;

    /// <summary>The intent kind of a blade <paramref name="swing"/> (a sword's, or the scythe's sweep).</summary>
    public static NetAttackKind OfSword(SwordSwing swing) => swing switch
    {
        SwordSwing.BackCut => NetAttackKind.SwordBackCut,
        SwordSwing.Chop => NetAttackKind.SwordChop,
        SwordSwing.Heavy => NetAttackKind.SwordHeavy,
        SwordSwing.ScytheReap => NetAttackKind.ScytheReap,
        _ => NetAttackKind.SwordCut,
    };

    /// <summary>The blade swing <paramref name="kind"/> names (a sword's, or the scythe's sweep); throws for a kind
    /// that is neither.</summary>
    public static SwordSwing SwordSwingOf(NetAttackKind kind) => kind switch
    {
        NetAttackKind.SwordCut => SwordSwing.Cut,
        NetAttackKind.SwordBackCut => SwordSwing.BackCut,
        NetAttackKind.SwordChop => SwordSwing.Chop,
        NetAttackKind.SwordHeavy => SwordSwing.Heavy,
        NetAttackKind.ScytheReap => SwordSwing.ScytheReap,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a sword swing"),
    };

    /// <summary>Whether an attack of <paramref name="kind"/> carries the share of a full charge it was let go with.</summary>
    public static bool IsCharged(NetAttackKind kind) => kind is NetAttackKind.SwordHeavy or NetAttackKind.WhipLash;

    /// <summary>The swing other clients see for an attack of <paramref name="kind"/>.</summary>
    public static NetPlayerAction ActionOf(NetAttackKind kind) => kind switch
    {
        NetAttackKind.Slice => NetPlayerAction.Slice,
        NetAttackKind.SliceReturn => NetPlayerAction.SliceReturn,
        NetAttackKind.SwordCut => NetPlayerAction.SwordCut,
        NetAttackKind.SwordBackCut => NetPlayerAction.SwordBackCut,
        NetAttackKind.SwordChop => NetPlayerAction.SwordChop,
        NetAttackKind.SwordHeavy => NetPlayerAction.SwordHeavy,
        NetAttackKind.ScytheReap => NetPlayerAction.ScytheReap,
        NetAttackKind.WhipLash => NetPlayerAction.WhipLash,
        _ => NetPlayerAction.Punch,
    };
}
