namespace VoxelEngine.Effects.Tower;

/// <summary>
/// The order of the altar ritual's show, GL-free: how far each of its parts is at a share <c>progress</c> (0..1) of the
/// ritual's time. The signs light one after another, then bone dust and souls gather, then the column and the light grow
/// until the king arrives at 1.
/// </summary>
internal static class AltarRitual
{
    /// <summary>How brightly the sign of tablet <paramref name="index"/> burns, 0..1.</summary>
    internal static float SignLight(int index, float progress)
    {
        var from = AltarRitualConfig.FirstSignAt + index * AltarRitualConfig.SignStep;
        return MathUtils.SmoothStep(from, from + AltarRitualConfig.SignFade, progress);
    }

    /// <summary>How many signs have begun to burn.</summary>
    internal static int SignsLit(float progress)
    {
        var lit = 0;
        while (lit < AltarRitualConfig.Tablets && SignLight(lit, progress) > 0f) lit++;
        return lit;
    }

    /// <summary>How far the tablets have risen from their waiting height, 0..1.</summary>
    internal static float Lifted(float progress) => MathUtils.SmoothStep(0f, AltarRitualConfig.GatherFull, progress);

    /// <summary>The share of the full rate at which dust and souls set out for the altar.</summary>
    internal static float Gathering(float progress) => progress >= AltarRitualConfig.GatherUntil
        ? 0f
        : MathUtils.SmoothStep(AltarRitualConfig.GatherFrom, AltarRitualConfig.GatherFull, progress);

    /// <summary>How much of its height the column has, 0..1.</summary>
    internal static float Column(float progress) => MathUtils.SmoothStep(AltarRitualConfig.ColumnFrom, 1f, progress);

    /// <summary>The share of its full strength the altar's light has, slow at first.</summary>
    internal static float Light(float progress) =>
        MathUtils.EaseInQuad(MathUtils.InverseLerp(AltarRitualConfig.LightFrom, 1f, progress));

    /// <summary>How fast the tablets go round, in turns a second.</summary>
    internal static float TurnsPerSecond(float progress) => MathUtils.Lerp(AltarRitualConfig.IdleTurnsPerSecond,
        AltarRitualConfig.RitualTurnsPerSecond, MathUtils.EaseInQuad(progress));
}
