using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Posing;

/// <summary>
/// A Blockbench rig's parts by index, ordered so a whole pose is filled in one pass: every part's bone is sampled once and
/// multiplied onto its parent's finished matrix, where <see cref="RigPose.PartMatrix"/> walks from the part to its root
/// again for each one. Both give the same matrices, bit for bit. Also knows how far the rig can reach
/// (<see cref="Reach"/>), so a mob out of sight is never posed. GL-free and immutable.
/// </summary>
public sealed class RigSkeleton
{
    // A Catmull-Rom segment passes its keys by at most this much of the largest one: the sum of its weights' sizes
    private const float KeyOvershoot = 1.25f;

    private readonly PlayerRig.RigPart[] _parts;
    private readonly int[] _parents;
    private readonly float[] _handDepths;

    // The parts, parents first, and those RigPose gives the identity: in a cycle, or past its longest chain
    private readonly int[] _order;
    private readonly int[] _unposed;

    public RigSkeleton(PlayerRig rig)
    {
        Rig = rig;
        Names = [.. rig.Parts.Keys];
        Array.Sort(Names, StringComparer.Ordinal);
        _parts = Array.ConvertAll(Names, name => rig.Parts[name]);
        _parents = Array.ConvertAll(_parts, part => part.Parent == null ? -1 : IndexOf(part.Parent));
        _handDepths = Array.ConvertAll(_parts, HandDepth);

        var byDepth = new List<(int Depth, int Part)>();
        var unposed = new List<int>();
        for (var i = 0; i < _parts.Length; i++)
        {
            var depth = 0;
            for (var p = _parents[i]; p >= 0 && depth <= RigPose.MaxChainDepth; p = _parents[p]) depth++;
            if (depth <= RigPose.MaxChainDepth) byDepth.Add((depth, i));
            else unposed.Add(i);
        }

        byDepth.Sort();
        _order = byDepth.ConvertAll(p => p.Part).ToArray();
        _unposed = [.. unposed];
    }

    public PlayerRig Rig { get; }

    /// <summary>Every part's name, ordinal-sorted: what the part indices mean.</summary>
    public string[] Names { get; }

    /// <summary>The index of a part, or -1 when the rig has none of that name.</summary>
    public int IndexOf(string name) => Array.BinarySearch(Names, name, StringComparer.Ordinal) is >= 0 and var i ? i : -1;

    /// <summary>
    /// Fills <paramref name="parts"/> (one per <see cref="Names"/>) with every part's world matrix under
    /// <paramref name="pose"/>, the rig standing on <paramref name="root"/>.
    /// </summary>
    public void Pose<TPose>(TPose pose, in Matrix4x4 root, Span<Matrix4x4> parts) where TPose : IBonePose
    {
        foreach (var i in _order)
        {
            var parent = _parents[i];
            parts[i] = parent < 0
                ? RigPose.Link(pose.LocalTransform(Names[i]), _parts[i], null) * root
                : RigPose.Link(pose.LocalTransform(Names[i]), _parts[i], _parts[parent]) * parts[parent];
        }

        foreach (var i in _unposed) parts[i] = Matrix4x4.Identity;
    }

    /// <summary>One part alone, on a root of its own (<see cref="RigPose.PartMatrix"/>).</summary>
    public Matrix4x4 PoseOne<TPose>(TPose pose, int part, in Matrix4x4 root) where TPose : IBonePose =>
        RigPose.PartMatrix(pose, Names[part], Rig, root);

    /// <summary>The anchor of an item held by the part named <paramref name="hand"/>, in a pose <see cref="Pose"/> filled:
    /// its matrix moved down to the bottom of its lowest cube; the identity for a part the rig lacks.</summary>
    public Matrix4x4 HandAnchor(string hand, ReadOnlySpan<Matrix4x4> parts) =>
        IndexOf(hand) is >= 0 and var i ? Matrix4x4.CreateTranslation(0f, _handDepths[i], 0f) * parts[i] : Matrix4x4.Identity;

    /// <summary>How far below its pivot a part's lowest cube ends, 0 for a part without cubes: where a hand holds.</summary>
    internal static float HandDepth(PlayerRig.RigPart part)
    {
        var depth = 0f;
        foreach (var cube in part.Cubes)
            depth = MathF.Min(depth, cube.Min.Y);
        return depth;
    }

    /// <summary>
    /// The most any point of the rig can be from its root's origin, whatever mix of <paramref name="clips"/> plays: down each
    /// chain the pivot offsets, the largest shift and scale any clip keys, and the farthest corner, as if every joint were
    /// stretched straight out. <paramref name="held"/> gives, for a part index, how far what the part carries reaches
    /// from its pivot (an armor shell, an item in the hand).
    /// </summary>
    public float Reach(IReadOnlyList<AnimationClip> clips, Func<int, float> held)
    {
        var pivots = new float[_parts.Length];
        var scales = new float[_parts.Length];
        var reach = 0f;
        foreach (var i in _order)
        {
            var (shift, scale) = Largest(clips, Names[i]);
            var parent = _parents[i];
            var offset = (_parts[i].Pivot - (parent < 0 ? Vector3.Zero : _parts[parent].Pivot)).Length();
            // An overlay's shift comes on top of the blended one
            pivots[i] = (parent < 0 ? 0f : pivots[parent]) + (parent < 0 ? 1f : scales[parent]) * (offset + 2f * shift);
            scales[i] = (parent < 0 ? 1f : scales[parent]) * scale;
            reach = MathF.Max(reach, pivots[i] + scales[i] * MathF.Max(Extent(_parts[i]), held(i)));
        }

        return reach;
    }

    // The largest translation and scale any clip can give a bone; a bone at rest has none and 1
    private static (float Shift, float Scale) Largest(IReadOnlyList<AnimationClip> clips, string bone)
    {
        var (shift, scale) = (0f, 1f);
        foreach (var clip in clips)
        {
            if (!clip.Tracks.TryGetValue(bone, out var track)) continue;
            foreach (var key in track.Position) shift = MathF.Max(shift, key.Value.Length() * KeyOvershoot);
            foreach (var key in track.Scale)
            {
                var size = Vector3.Abs(key.Value);
                scale = MathF.Max(scale, MathF.Max(size.X, MathF.Max(size.Y, size.Z)) * KeyOvershoot);
            }
        }

        return (shift, scale);
    }

    // How far from its pivot a part's farthest corner lies
    private static float Extent(PlayerRig.RigPart part)
    {
        var farthest = 0f;
        foreach (var cube in part.Cubes)
        {
            farthest = MathF.Max(farthest, Vector3.Max(Vector3.Abs(cube.Min), Vector3.Abs(cube.Max)).Length());
            if (cube.Polygons == null) continue;
            foreach (var face in cube.Polygons)
                foreach (var corner in face.Positions)
                    farthest = MathF.Max(farthest, (corner + cube.Offset).Length());
        }

        return farthest;
    }
}
