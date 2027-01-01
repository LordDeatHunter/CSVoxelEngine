using System;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>The upright block of rock a column belongs to, as the joints of a hollow's walls part them: its hash and whether the
/// column lies in the joint between two of them. A jittered lattice, so the blocks are uneven and never cut at a chunk's
/// edge.</summary>
internal readonly record struct HollowJoint(ulong Block, bool IsGap)
{
    internal static HollowJoint At(int x, int z)
    {
        const float spacing = DesertHollowConfig.JointSpacing;
        var (cellX, cellZ) = ((int)MathF.Floor(x / spacing), (int)MathF.Floor(z / spacing));
        var (first, second) = (float.MaxValue, float.MaxValue);
        var block = 0UL;
        for (var gx = cellX - 1; gx <= cellX + 1; gx++)
        for (var gz = cellZ - 1; gz <= cellZ + 1; gz++)
        {
            var hash = SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ DesertHollowConfig.JointSalt);
            var dx = (gx + 0.1f + 0.8f * SplitMix64.Unit(hash, 0)) * spacing - x;
            var dz = (gz + 0.1f + 0.8f * SplitMix64.Unit(hash, 1)) * spacing - z;
            var distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance < first) (first, second, block) = (distance, first, hash);
            else if (distance < second) second = distance;
        }
        return new HollowJoint(block, second - first < DesertHollowConfig.JointWidth);
    }
}
