using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Fossils;

/// <summary>
/// A dinosaur whose bones can be put together on a museum pedestal (<see cref="FossilDefinition"/>), with its loaded
/// skeleton: <paramref name="Bones"/> names each part's group in it. What stands of one is a bit for each of its parts. GL-free.
/// </summary>
public sealed record FossilSkeleton(byte SaveId, string Name, ushort PedestalId, Vector3 At, float Yaw, ushort[] Parts, string[] Bones, PlayerRig Rig)
{
    /// <summary>Most parts one may have: what two of the space's state bytes hold.</summary>
    public const int MaxParts = 14;

    /// <summary>The bits of a skeleton with nothing missing.</summary>
    public int Whole => (1 << Parts.Length) - 1;

    /// <summary>How many parts <paramref name="bones"/> lacks.</summary>
    public int MissingFrom(int bones) => Parts.Length - BitOperations.PopCount((uint)(bones & Whole));

    /// <summary>The bit of the part <paramref name="itemId"/> is, or 0 when it is none of this dinosaur's.</summary>
    public int BitOf(ushort itemId)
    {
        var index = Array.IndexOf(Parts, itemId);
        return index < 0 ? 0 : 1 << index;
    }

    /// <summary>The middle of a part in the skeleton's own space.</summary>
    internal Vector3 MiddleOf(int part)
    {
        var bone = Rig.Parts[Bones[part]];
        var min = bone.Cubes.Select(cube => cube.Min).Aggregate(Vector3.Min);
        var max = bone.Cubes.Select(cube => cube.Max).Aggregate(Vector3.Max);
        return bone.Pivot + (min + max) * 0.5f;
    }

    /// <summary>The world transform of the skeleton on the pedestal <paramref name="type"/> whose anchor stands at
    /// <paramref name="anchor"/>.</summary>
    public Matrix4x4 PlacedOn(BlockType type, Vector3 anchor, int facing)
    {
        var at = type.Multiblock!.ToWorld(anchor, facing, At);
        // The pedestal's quarter turn, read off where it takes the authored east and south
        var (east, south) = (MultiblockShape.RotateDirection(Vector3.UnitX, facing), MultiblockShape.RotateDirection(Vector3.UnitZ, facing));
        var turn = new Matrix4x4(east.X, 0f, east.Z, 0f, 0f, 1f, 0f, 0f, south.X, 0f, south.Z, 0f, 0f, 0f, 0f, 1f);
        return Matrix4x4.CreateRotationY(Yaw * MathF.PI / 180f) * turn * Matrix4x4.CreateTranslation(at);
    }
}
