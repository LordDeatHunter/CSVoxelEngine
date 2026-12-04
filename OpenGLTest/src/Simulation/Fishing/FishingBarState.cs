using System;
using System.IO;
using VoxelEngine.Networking;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// What the reel minigame's bar shows (<see cref="FishingMinigame.State"/>), the one shape singleplayer's HUD reads off the
/// local game and the server sends its angler (<see cref="NetMessage.FishingState"/>, through <see cref="WriteNet"/> and
/// <see cref="ReadNet"/>): the marker on the -1..1 bar, the outside timer as a share of its limit (1 lets the fish go),
/// the catch's progress 0..1, the side the fish pulls toward and the outcome.
/// </summary>
public readonly record struct FishingBarState(float Marker, float OutsideShare, float Progress, int PullSide,
    FishingOutcome Outcome)
{
    /// <summary>Writes <paramref name="bar"/>, or that none is up.</summary>
    public static void WriteNet(PacketWriter writer, FishingBarState? bar)
    {
        writer.Write(bar.HasValue);
        if (bar is not { } state) return;
        writer.Write(state.Marker);
        writer.Write(state.OutsideShare);
        writer.Write(state.Progress);
        writer.Write((byte)(state.PullSide < 0 ? 0 : 1));
        writer.Write((byte)state.Outcome);
    }

    /// <summary>Reads what <see cref="WriteNet"/> wrote; a bad frame throws <see cref="InvalidDataException"/>.</summary>
    public static FishingBarState? ReadNet(PacketReader reader)
    {
        if (!reader.ReadBool()) return null;
        var marker = Finite(reader.ReadFloat());
        var outside = Finite(reader.ReadFloat());
        var progress = Finite(reader.ReadFloat());
        var side = reader.ReadByte() == 0 ? -1 : 1;
        var outcome = (FishingOutcome)reader.ReadByte();
        if (outcome > FishingOutcome.Escaped) throw new InvalidDataException($"unknown fishing outcome {(byte)outcome}");
        return new FishingBarState(Math.Clamp(marker, -2f, 2f), MathUtils.Clamp01(outside), MathUtils.Clamp01(progress),
            side, outcome);
    }

    private static float Finite(float value) =>
        float.IsFinite(value) ? value : throw new InvalidDataException("fishing bar value is not finite");
}
