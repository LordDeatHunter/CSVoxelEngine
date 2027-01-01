using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.Blasts"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per blast
/// <c>(Vector3 center, float radius)</c>, all a client needs to show it (<see cref="ExplosiveEffects.Show"/>): the hole, the
/// damage and the shoves come as what they changed. The reader refuses, as <see cref="InvalidDataException"/>, a count past
/// <see cref="NetworkConfig.NetBlastsPerBroadcast"/>, a radius no explosive may have and a center that is not finite.
/// </summary>
public static class BlastCodec
{
    public static void Write(PacketWriter writer, IReadOnlyList<Blast> blasts)
    {
        writer.Write(blasts.Count);
        foreach (var blast in blasts)
        {
            writer.Write(blast.Center);
            writer.Write(blast.Radius);
        }
    }

    /// <summary>Reads a frame's blasts into <paramref name="into"/> (cleared first), none of which deals any damage.</summary>
    public static void Read(PacketReader reader, List<Blast> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > NetworkConfig.NetBlastsPerBroadcast)
            throw new InvalidDataException($"blast frame of {count} blasts");
        for (var i = 0; i < count; i++)
        {
            var center = reader.ReadVector3();
            if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z))
                throw new InvalidDataException("blast at a non-finite position");
            var radius = reader.ReadFloat();
            if (!(radius > 0f && radius <= ExplosionConfig.MaxRadius))
                throw new InvalidDataException($"blast of radius {radius}");
            into.Add(new Blast(center, radius, 0));
        }
    }

    /// <summary>The blasts of <paramref name="queued"/> a player at <paramref name="viewer"/> is near enough to feel
    /// (<see cref="ExplosiveEffects.ReachOf"/>).</summary>
    public static void SelectFor(IReadOnlyList<Blast> queued, Vector3 viewer, List<Blast> into)
    {
        into.Clear();
        foreach (var blast in queued)
            if (Vector3.Distance(viewer, blast.Center) < ExplosiveEffects.ReachOf(blast.Radius))
                into.Add(blast);
    }
}
