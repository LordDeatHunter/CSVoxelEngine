namespace VoxelEngine.Electricity;

/// <summary>The wire a click would hang: its line, what it costs and whether it may be hung. The preview draws it and the
/// click hangs it, so what is shown is what is built.</summary>
/// <param name="Curve">The line it would hang in, sag and all.</param>
/// <param name="ItemId">The wire item it is hung from.</param>
/// <param name="Verdict">Whether it may be hung.</param>
public sealed record WirePlan(WireCurve Curve, ushort ItemId, WireVerdict Verdict)
{
    /// <summary>Wire items it costs.</summary>
    public int Items => WireRules.ItemsFor(Curve.Length);

    /// <summary>Whether the preview shows it as one that could stand: hung now, or still looking for its other
    /// connector.</summary>
    public bool Possible => Verdict is WireVerdict.Ok or WireVerdict.NoConnector;

    /// <summary>What the player reads by the preview.</summary>
    public string Text => Verdict switch
    {
        WireVerdict.Ok => $"{Curve.Length:0.#} m, {Items} wire",
        WireVerdict.TooFar => $"Too far: {Curve.Length:0.#} of {ElectricConfig.MaxWireBlocks:0} m",
        WireVerdict.Blocked => "Something solid is in the way",
        WireVerdict.NoConnector => $"{Curve.Length:0.#} m: aim at another connector",
        WireVerdict.SameConnector => "Aim at another connector",
        WireVerdict.Duplicate => "A wire already joins these two",
        WireVerdict.Full => "That connector holds no more wires",
        WireVerdict.NotLoaded => "The other end is too far away",
        _ => $"Needs {Items} wire",
    };
}
