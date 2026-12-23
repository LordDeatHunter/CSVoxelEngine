using System;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How a smeltery carburizes (its <c>kiln.carburize</c> object, PR-6): each unit of
/// <see cref="InputId"/> (the iron bloom) packed with one of <see cref="CarburizerId"/> (coke) becomes one
/// <see cref="ResultId"/> (a steel bloom) after <see cref="Seconds"/> of fire kept in the bloomery's heat band by a
/// bellows at one of its <see cref="Tuyeres"/>. Up to <see cref="Cap"/> of each are packed in at once.
/// </summary>
public sealed record CarburizeProfile(ushort InputId, ushort CarburizerId, ushort ResultId, float Seconds, int Cap,
    (int X, int Y, int Z)[] Tuyeres)
{
    /// <summary>Largest legal cap.</summary>
    public const int MaxCap = 64;

    /// <summary>The found part the carburizer needs fitted before anything packs into it (the sealed retort), or null
    /// when it works as built.</summary>
    public StationFitting? Fitting { get; init; }

    /// <summary>A validated profile: seconds above 0 and at most 600, a cap in 1..<see cref="MaxCap"/>, three distinct
    /// items and tuyeres a <paramref name="size"/>-cell volume allows (<see cref="TuyereCells.Validate"/>); anything else
    /// throws an <see cref="ArgumentException"/> saying which.</summary>
    public static CarburizeProfile Create(ushort inputId, ushort carburizerId, ushort resultId, float seconds, int cap,
        (int X, int Y, int Z)[] tuyeres, int size)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f || seconds > 600f)
            throw new ArgumentException($"seconds {seconds}; a unit carburizes in more than 0 and at most 600 seconds.");
        if (cap is < 1 or > MaxCap)
            throw new ArgumentException($"cap {cap}; a smeltery packs 1..{MaxCap} units.");
        if (inputId == carburizerId || inputId == resultId || carburizerId == resultId)
            throw new ArgumentException("input, carburizer and result that are not three distinct items.");
        TuyereCells.Validate(tuyeres, size, "carburizing smeltery");
        return new CarburizeProfile(inputId, carburizerId, resultId, seconds, cap, tuyeres);
    }

    /// <summary>Whether a bellows at <paramref name="offset"/> from the anchor works it, turned to
    /// <paramref name="facing"/> (<see cref="TuyereCells.Contains"/>).</summary>
    public bool IsTuyere((int X, int Y, int Z) offset, int facing, int size) =>
        TuyereCells.Contains(Tuyeres, offset, facing, size);
}
