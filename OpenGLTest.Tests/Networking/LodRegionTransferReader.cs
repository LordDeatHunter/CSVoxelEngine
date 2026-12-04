using System;
using System.IO;
using VoxelEngine.Lod;
using VoxelEngine.Networking;

namespace VoxelEngine.Tests.Networking;

/// <summary>Consumes a complete far-LOD region in loopback tests, including its credit ACK. A region the server
/// cannot build yet (its columns are not all recorded) comes back refused: <see cref="Refused"/> counts those, and the
/// test asks again.</summary>
internal sealed class LodRegionTransferReader(Action<byte[]> send)
{
    private LodTransfer.Assembly? _assembly;

    /// <summary>How many requests the server answered with no region.</summary>
    internal int Refused { get; private set; }

    internal LodMeshData? Accept(NetMessage message, PacketReader reader)
    {
        switch (message)
        {
            case NetMessage.LodRegionBegin:
                _assembly = new LodTransfer.Assembly(LodTransfer.ReadBegin(reader));
                break;
            case NetMessage.LodRegionPage:
            {
                var nonce = reader.ReadInt();
                var generation = reader.ReadInt();
                var ordinal = reader.ReadInt();
                if (_assembly is not { } assembly ||
                    !assembly.Add(nonce, ordinal, reader.ReadBytes(LodTransfer.PageBytes), generation))
                    throw new InvalidDataException("Invalid test LOD page.");
                break;
            }
            case NetMessage.LodRegionComplete:
            {
                var nonce = reader.ReadInt();
                var key = new LodTransfer.Key(reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
                var generation = reader.ReadInt();
                var status = reader.ReadByte();
                if (status == LodTransfer.Rejected && _assembly == null)
                {
                    Refused++;
                    return null;
                }

                if (status != LodTransfer.Applied ||
                    _assembly is not { } assembly || assembly.Header.Region != key ||
                    assembly.Header.Generation != generation)
                    throw new InvalidDataException("Invalid test LOD completion.");
                var result = LodNetCodec.Decode(assembly.Finish(nonce));
                using var ack = new PacketWriter(NetMessage.LodRegionAck);
                ack.Write(nonce).Write(key.Level).Write(key.X).Write(key.Z)
                    .Write(generation).Write(LodTransfer.Applied);
                send(ack.ToArray());
                _assembly = null;
                return result;
            }
        }
        return null;
    }
}
