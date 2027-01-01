using System;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The six leaves that cover the Old Bloom, a sixth of a turn apart: the three over its hearts and the three between them.
/// A blow it shrugs off sets the one leaf it fell on swaying about its base, over whatever clip plays. Each leaf has one bit
/// that flips with every such blow (<see cref="Packed"/>), so a client's mirror sways the same one. GL-free.
/// </summary>
internal sealed class BloomLeaves
{
    public const int Count = 6;

    /// <summary>The parts of each leaf and of its tip (null for one without), leaf by leaf round the stalk.</summary>
    public static readonly (string Leaf, string? Tip)[] Parts =
    [
        ("Guard_1", "GuardTip_1"), ("Sepal_1", null), ("Guard_2", "GuardTip_2"), ("Sepal_2", null),
        ("Guard_3", "GuardTip_3"), ("Sepal_3", null),
    ];

    // Seconds since each leaf was struck, held at the end of its sway
    private readonly float[] _ages = new float[Count];
    private int _unshown;

    public BloomLeaves() => Array.Fill(_ages, JuiceConfig.GardenLeafWobbleSeconds);

    /// <summary>One bit a leaf, flipped by every blow that made it sway.</summary>
    public int Packed { get; private set; }

    /// <summary>The side of the stalk leaf <paramref name="leaf"/> stands on, a unit vector on the ground.</summary>
    public static Vector3 SideOf(int leaf)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * leaf / Count);
        return new Vector3(sin, 0f, -cos);
    }

    /// <summary>The leaf a blow from <paramref name="toward"/>, as seen from the stalk, falls on.</summary>
    public static int Facing(Vector3 toward)
    {
        var sixth = (int)MathF.Round(MathF.Atan2(toward.X, -toward.Z) / (MathF.Tau / Count));
        return (sixth + Count) % Count;
    }

    /// <summary>Whether leaf <paramref name="leaf"/> still sways.</summary>
    public bool Sways(int leaf) => _ages[leaf] < JuiceConfig.GardenLeafWobbleSeconds;

    /// <summary>A blow from <paramref name="toward"/> was shrugged off. One that follows the last on the same leaf too
    /// closely (a held spell) changes nothing, so every flip of its bit outlives a snapshot.</summary>
    public void Strike(Vector3 toward)
    {
        var leaf = Facing(toward);
        if (_ages[leaf] < GardenBossConfig.LeafRestrikeSeconds) return;
        Packed ^= 1 << leaf;
        Shake(leaf);
    }

    /// <summary>A client's mirror takes the server's bits: every leaf whose bit moved sways, unless these are the
    /// <paramref name="first"/> it ever sees.</summary>
    public void Mirror(int packed, bool first)
    {
        var moved = first ? 0 : packed ^ Packed;
        Packed = packed;
        for (var leaf = 0; leaf < Count; leaf++)
            if ((moved & 1 << leaf) != 0) Shake(leaf);
    }

    private void Shake(int leaf)
    {
        _ages[leaf] = 0f;
        _unshown |= 1 << leaf;
    }

    /// <summary>True once per struck leaf, for its sound and its chips.</summary>
    public bool TryTakeStruck(out int leaf)
    {
        leaf = BitOperations.TrailingZeroCount(_unshown);
        if (_unshown == 0) return false;
        _unshown &= _unshown - 1;
        return true;
    }

    /// <summary>Runs every sway on.</summary>
    public void Tick(float deltaTime)
    {
        for (var leaf = 0; leaf < Count; leaf++)
            _ages[leaf] = MathF.Min(_ages[leaf] + deltaTime, JuiceConfig.GardenLeafWobbleSeconds);
    }

    /// <summary>Bends the swaying leaves of a finished pose that stands on <paramref name="root"/>: knocked in toward the
    /// stalk first, then back and forth, the tip following a little late.</summary>
    public void Pose(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        for (var leaf = 0; leaf < Count; leaf++)
        {
            if (!Sways(leaf)) continue;
            var (name, tipName) = Parts[leaf];
            var part = skeleton.IndexOf(name);
            if (part < 0) continue;
            // About this axis a leaf leans outward
            var axis = Vector3.Normalize(Vector3.TransformNormal(Vector3.Cross(Vector3.UnitY, SideOf(leaf)), root));
            var bend = Lean(parts[part].Translation, axis, _ages[leaf], JuiceConfig.GardenLeafWobbleRadians);
            if (tipName != null && skeleton.IndexOf(tipName) is >= 0 and var tip)
                parts[tip] = parts[tip]
                             * Lean(parts[tip].Translation, axis, _ages[leaf] - JuiceConfig.GardenLeafTipLagSeconds,
                                 JuiceConfig.GardenLeafWobbleRadians * JuiceConfig.GardenLeafTipFactor)
                             * bend;
            parts[part] *= bend;
        }
    }

    private static Matrix4x4 Lean(Vector3 pivot, Vector3 axis, float age, float radians)
    {
        var sway = MathUtils.DampedWobble(age / JuiceConfig.GardenLeafWobbleSeconds, JuiceConfig.GardenLeafWobbleCycles);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(axis, -radians * sway)
               * Matrix4x4.CreateTranslation(pivot);
    }
}
