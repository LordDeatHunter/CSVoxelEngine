namespace VoxelEngine.Config;

/// <summary>Tuning of the covered log pile that smolders into charcoal (<c>Simulation/Charcoal/CharcoalPileManager</c>).</summary>
public static class CharcoalConfig
{
    /// <summary>The most logs one pile may hold: a bigger stack (or a tree it touches) will not light.</summary>
    public const int MaxLogs = 64;

    /// <summary>The most faces of a pile that may stand open while it is lit: the gap the fire starter strikes through.
    /// More than that and nothing catches, so a bare tree or an uncovered stack is never lit.</summary>
    public const int MaxOpenFacesToLight = 1;

    /// <summary>Seconds any pile smolders, covered, before it is charcoal ...</summary>
    public const float SmolderBaseSeconds = 120f;

    /// <summary>... plus this many a log it holds.</summary>
    public const float SmolderSecondsPerLog = 2f;

    /// <summary>Seconds a lit pile may stand open (the gap it was lit through, or a cover dug away) before the air gets
    /// in and it catches fire.</summary>
    public const float OpenGraceSeconds = 20f;

    /// <summary>Seconds a pile that caught fire burns before it falls in: what had charred is charcoal, the rest ash.</summary>
    public const float BurnSeconds = 8f;

    /// <summary>Seconds between two checks of a lit pile's cover (its logs and every face round them).</summary>
    public const float CheckSeconds = 0.5f;

    /// <summary>Smoke puffs a second a covered pile seeps through its top, spread over its top cover cells.</summary>
    public const float SmokePerSecond = 4f;

    /// <summary>Flame and smoke puffs a second out of a burning pile's open faces.</summary>
    public const float FlamesPerSecond = 10f;
}
