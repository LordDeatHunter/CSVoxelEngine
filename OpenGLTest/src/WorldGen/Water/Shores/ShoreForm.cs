using System;

namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>One knot of a shore form's spine: its center, the form's half-width there, its height over the bank and the
/// chance a column there roots a tree (<see cref="LakeHeads"/>).</summary>
internal readonly record struct ShoreNode(float X, float Z, float Radius, float Crest, float Wood);

/// <summary>
/// One shape set along a lake's shore (<see cref="ShoreForms"/>): a spine of <see cref="ShoreNode"/>s whose widths lerp
/// from knot to knot. It adds land to the lake (<see cref="IsLand"/>; <see cref="IsSteep"/> for a rock headland) or water
/// to the land. The first node is its root.
/// </summary>
internal sealed class ShoreForm
{
    internal ShoreForm(ShoreFormKind kind, ShoreNode[] nodes, Biome flora)
    {
        Kind = kind;
        Flora = flora;
        Nodes = nodes;
        var (minX, maxX, minZ, maxZ) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
        foreach (var n in nodes)
        {
            minX = MathF.Min(minX, n.X - n.Radius);
            maxX = MathF.Max(maxX, n.X + n.Radius);
            minZ = MathF.Min(minZ, n.Z - n.Radius);
            maxZ = MathF.Max(maxZ, n.Z + n.Radius);
        }
        (CenterX, CenterZ) = ((minX + maxX) / 2f, (minZ + maxZ) / 2f);
        foreach (var n in nodes)
            Reach = MathF.Max(Reach, MathF.Sqrt((n.X - CenterX) * (n.X - CenterX) + (n.Z - CenterZ) * (n.Z - CenterZ)) + n.Radius);
    }

    internal ShoreFormKind Kind { get; }
    internal ShoreNode[] Nodes { get; }

    /// <summary>The woodland its trees and undergrowth come from where its own land is open (steppe, frozen).</summary>
    internal Biome Flora { get; }

    internal bool IsLand => Kind is not (ShoreFormKind.Bay or ShoreFormKind.Inlet);
    internal bool IsSteep => Kind == ShoreFormKind.Headland;

    /// <summary>The circle holding every node's disc.</summary>
    internal float CenterX { get; }
    internal float CenterZ { get; }
    internal float Reach { get; }
}
