using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A bounded cloud: the union of overlapping puffs, rounded above and below alike, cut only at <see cref="CapY"/> (a
/// collar's flat top). Its growers (<see cref="LobedCumulus"/>, <see cref="CloudWorm"/>) place every puff well inside
/// another, so the cloud is one face-connected body with no loose cell. Shared shape code; a pure value of its fields.
/// </summary>
internal sealed class PuffCloud : ISolidShape
{
    private readonly CloudPuff[] _puffs;

    internal PuffCloud(CloudForm form, CloudPuff[] puffs, int capY = int.MaxValue)
    {
        Form = form;
        CapY = capY;
        _puffs = puffs;
        float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
        foreach (ref readonly var puff in puffs.AsSpan())
        {
            (minX, maxX) = (MathF.Min(minX, puff.X - puff.Radius), MathF.Max(maxX, puff.X + puff.Radius));
            (minY, maxY) = (MathF.Min(minY, puff.Y - puff.Half), MathF.Max(maxY, puff.Y + puff.Half));
            (minZ, maxZ) = (MathF.Min(minZ, puff.Z - puff.Radius), MathF.Max(maxZ, puff.Z + puff.Radius));
        }

        Bounds = ((int)MathF.Floor(minX), (int)MathF.Floor(minY), (int)MathF.Floor(minZ),
            (int)MathF.Floor(maxX), Math.Min(capY, (int)MathF.Floor(maxY)), (int)MathF.Floor(maxZ));
    }

    /// <summary>What kind of cloud this is.</summary>
    internal CloudForm Form { get; }

    /// <summary>The highest cell the cloud may hold (a collar's flat top), or more than its puffs reach.</summary>
    internal int CapY { get; }

    /// <summary>The puffs, the main one first.</summary>
    internal ReadOnlySpan<CloudPuff> Puffs => _puffs;

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds { get; }

    /// <summary>The same cloud moved by whole cells, so not one of its cells changes.</summary>
    internal PuffCloud Moved(int x, int y, int z)
    {
        var puffs = new CloudPuff[_puffs.Length];
        for (var i = 0; i < puffs.Length; i++)
            puffs[i] = _puffs[i] with { X = _puffs[i].X + x, Y = _puffs[i].Y + y, Z = _puffs[i].Z + z };
        return new PuffCloud(Form, puffs, CapY == int.MaxValue ? CapY : CapY + y);
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        if (y > CapY) return false;
        foreach (ref readonly var puff in _puffs.AsSpan())
        {
            var dx = (x + 0.5f - puff.X) / puff.Radius;
            var dy = (y + 0.5f - puff.Y) / puff.Half;
            var dz = (z + 0.5f - puff.Z) / puff.Radius;
            if (dx * dx + dy * dy + dz * dz <= 1f) return true;
        }

        return false;
    }

    /// <summary>Whether the cloud may come within <paramref name="gap"/> cells of rows <paramref name="low"/>..<paramref name="high"/>
    /// of column (x, z): measured from the upright drum round each puff, so never too late.</summary>
    internal bool IsNear(int x, int z, int low, int high, int gap)
    {
        foreach (ref readonly var puff in _puffs.AsSpan())
        {
            var reach = puff.Radius + gap + 1f;
            var dx = x + 0.5f - puff.X;
            var dz = z + 0.5f - puff.Z;
            if (dx * dx + dz * dz <= reach * reach && puff.Y - puff.Half - gap <= high + 1f && puff.Y + puff.Half + gap >= low)
                return true;
        }

        return false;
    }
}
