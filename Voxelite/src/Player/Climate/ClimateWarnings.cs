namespace VoxelEngine.Player.Climate;

/// <summary>
/// The one line the HUD shows when the climate starts to hurt, GL-free: <see cref="Observe"/> watches a player's
/// gauges (stepped in singleplayer, mirrored on a client, so both see the same) and returns the line on the frame a
/// gauge reaches its hurt threshold, once per crossing.
/// </summary>
public sealed class ClimateWarnings
{
    /// <summary>The line when the heat gauge reaches its threshold and starts to drain health.</summary>
    public const string HeatLine = "The heat is wearing you down: find water or cooler ground";

    /// <summary>The line when the cold gauge reaches its threshold and starts to hit.</summary>
    public const string ColdLine = "The cold bites: get to a fire or wrap up warm";

    private bool _heatHurt;
    private bool _coldHurt;

    /// <summary>The line to show this frame (a gauge just started to hurt), else null.</summary>
    public string? Observe(ClimateExposure exposure)
    {
        var heat = exposure.HeatHurts;
        var cold = exposure.ColdHurts;
        var line = heat && !_heatHurt ? HeatLine : cold && !_coldHurt ? ColdLine : null;
        _heatHurt = heat;
        _coldHurt = cold;
        return line;
    }
}
