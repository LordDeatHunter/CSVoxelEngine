using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Player.Scenes;

namespace VoxelEngine.Networking;

/// <summary>
/// The <see cref="NetMessage.Scene"/> frame, its only writer and reader: a count byte (0: the scene is over), then per shot
/// <c>(Vector3 from, Vector3 to, Vector3 lookAt, Vector3 lookTo, float fov, float seconds)</c>. The reader refuses more than
/// <see cref="MaxShots"/> shots and a shot no camera could show as <see cref="InvalidDataException"/>.
/// </summary>
public static class SceneNetCodec
{
    public const int MaxShots = 16;
    private const float MaxShotSeconds = 60f;

    public static void Write(PacketWriter writer, IReadOnlyList<SceneShot> shots)
    {
        writer.Write((byte)shots.Count);
        foreach (var shot in shots)
        {
            writer.Write(shot.From);
            writer.Write(shot.To);
            writer.Write(shot.LookAt);
            writer.Write(shot.LookTo ?? shot.LookAt);
            writer.Write(shot.Fov);
            writer.Write(shot.Seconds);
        }
    }

    public static SceneShot[] Read(PacketReader reader)
    {
        var count = reader.ReadByte();
        if (count > MaxShots) throw new InvalidDataException($"scene of {count} shots");
        var shots = new SceneShot[count];
        for (var i = 0; i < count; i++)
        {
            Vector3 from = reader.ReadVector3(), to = reader.ReadVector3(), at = reader.ReadVector3(), over = reader.ReadVector3();
            float fov = reader.ReadFloat(), seconds = reader.ReadFloat();
            var sum = from + to + at + over;
            if (!float.IsFinite(sum.X + sum.Y + sum.Z) || fov is not (> 1f and < 170f) || seconds is not (> 0f and <= MaxShotSeconds))
                throw new InvalidDataException($"scene shot of {fov} degrees for {seconds} s");
            shots[i] = new SceneShot(from, to, at, fov, seconds, over == at ? null : over);
        }
        return shots;
    }
}
