using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire form of the called swarms near a player (<see cref="NetMessage.Swarms"/>): a count byte, then per swarm its id,
/// its kind, phase and count of insects as a byte each, its position and velocity and the half width and half height of what
/// it is all over. The insects are never sent. The reader refuses, as <see cref="InvalidDataException"/>, a kind or phase
/// this build does not know, a non-finite or oversized field and more insects than one player may have.
/// </summary>
public static class SwarmsCodec
{
    // The largest body a swarm can be all over, in blocks, either way
    private const float MaxExtent = 64f;

    /// <summary>The swarms of <paramref name="all"/> within <see cref="SwarmConfig.NetRangeBlocks"/> of
    /// <paramref name="viewer"/>, at most 255.</summary>
    public static void SelectFor(IReadOnlyList<SwarmView> all, Vector3 viewer, List<SwarmView> into)
    {
        into.Clear();
        const float reach = SwarmConfig.NetRangeBlocks * SwarmConfig.NetRangeBlocks;
        foreach (var swarm in all)
            if (into.Count < byte.MaxValue && Vector3.DistanceSquared(viewer, swarm.Position) < reach)
                into.Add(swarm);
    }

    public static void Write(PacketWriter writer, IReadOnlyList<SwarmView> swarms)
    {
        writer.Write((byte)swarms.Count);
        foreach (var swarm in swarms)
        {
            writer.Write(swarm.Id);
            writer.Write((byte)swarm.Kind).Write((byte)swarm.Phase).Write((byte)swarm.Count);
            writer.Write(swarm.Position);
            writer.Write(swarm.Velocity);
            writer.Write(swarm.Radius);
            writer.Write(swarm.HalfHeight);
        }
    }

    public static void Read(PacketReader reader, List<SwarmView> into)
    {
        into.Clear();
        var count = reader.ReadByte();
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadInt();
            var kind = (SwarmKind)reader.ReadByte();
            var phase = (SwarmPhase)reader.ReadByte();
            var insects = reader.ReadByte();
            var position = reader.ReadVector3();
            var velocity = reader.ReadVector3();
            var radius = reader.ReadFloat();
            var halfHeight = reader.ReadFloat();
            if (!Enum.IsDefined(kind) || !Enum.IsDefined(phase) || insects > SwarmConfig.MaxPerPlayer
                || !IsFinite(position) || !IsFinite(velocity) || !(radius >= 0f && radius <= MaxExtent)
                || !(halfHeight >= 0f && halfHeight <= MaxExtent))
                throw new InvalidDataException("swarm with an unknown, non-finite or oversized field");
            into.Add(new SwarmView(id, kind, phase, insects, position, velocity, radius, halfHeight));
        }
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
