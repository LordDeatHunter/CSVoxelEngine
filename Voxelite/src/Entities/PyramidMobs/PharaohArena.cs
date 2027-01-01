using System;
using System.Numerics;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The hall the pharaoh fights in, as his fight sees it: a level floor with four walls. Points of it are given along (in from
/// the doorway's wall) and across (from the middle). A chamber's own comes from <c>BurialChamber</c>; one raised anywhere else
/// fights in a square round where it stood (<see cref="Around"/>).
/// </summary>
/// <param name="Door">The middle of the doorway's wall, on the floor.</param>
/// <param name="Inward">The unit direction in from it.</param>
/// <param name="Length">How far in the hall goes.</param>
/// <param name="HalfWidth">Half its width.</param>
/// <param name="Height">Its height.</param>
internal readonly record struct PharaohArena(Vector3 Door, Vector3 Inward, float Length, float HalfWidth, float Height)
{
    // The recess before the slab belongs to the hall: how deep and how wide it is
    private const float RecessDepth = 1f;
    private const float RecessHalfWidth = 1.5f;
    private const float OpenHalfWidth = 16f;
    private const float OpenHeight = 9f;

    /// <summary>The unit direction across the hall.</summary>
    public Vector3 Side => new(-Inward.Z, 0f, Inward.X);

    /// <summary>The middle of the floor.</summary>
    public Vector3 Center => PointAt(Length * 0.5f, 0f);

    /// <summary>The open ground round somebody who stands at <paramref name="feet"/>.</summary>
    public static PharaohArena Around(Vector3 feet) =>
        new(feet - new Vector3(OpenHalfWidth, 0f, 0f), Vector3.UnitX, OpenHalfWidth * 2f, OpenHalfWidth, OpenHeight);

    /// <summary>The floor <paramref name="along"/> the hall and <paramref name="across"/> it.</summary>
    public Vector3 PointAt(float along, float across) => Door + Inward * along + Side * across;

    /// <summary>Where a point lies along and across the hall.</summary>
    public (float Along, float Across) Locate(Vector3 point)
    {
        var offset = point - Door;
        return (Vector3.Dot(offset, Inward), Vector3.Dot(offset, Side));
    }

    /// <summary>Whether a point is in the hall, the recess before its slab included.</summary>
    public bool Contains(Vector3 point)
    {
        var (along, across) = Locate(point);
        var up = point.Y - Door.Y;
        if (up < -1f || up > Height || along > Length) return false;
        return along >= 0f ? MathF.Abs(across) <= HalfWidth : along >= -RecessDepth && MathF.Abs(across) <= RecessHalfWidth;
    }

    /// <summary>The floor point nearest <paramref name="point"/> that is <paramref name="margin"/> clear of the walls.</summary>
    public Vector3 Clamp(Vector3 point, float margin)
    {
        var (along, across) = Locate(point);
        return PointAt(Math.Clamp(along, margin, Length - margin), Math.Clamp(across, margin - HalfWidth, HalfWidth - margin));
    }

    /// <summary>How far it is from <paramref name="from"/> along the unit <paramref name="direction"/> to a wall.</summary>
    public float ToWall(Vector3 from, Vector3 direction)
    {
        var (along, across) = Locate(from);
        var ahead = Vector3.Dot(direction, Inward);
        var aside = Vector3.Dot(direction, Side);
        var reach = float.MaxValue;
        if (MathF.Abs(ahead) > 1e-4f) reach = MathF.Min(reach, (ahead > 0f ? Length - along : -along) / ahead);
        if (MathF.Abs(aside) > 1e-4f) reach = MathF.Min(reach, (aside > 0f ? HalfWidth - across : -HalfWidth - across) / aside);
        return MathF.Max(0f, reach);
    }
}
