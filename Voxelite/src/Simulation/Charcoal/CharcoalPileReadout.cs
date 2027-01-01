using System;
using System.Collections.Generic;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Simulation.Charcoal;

/// <summary>
/// What the look-at label says over a lit log pile's logs or cover (<see cref="CharcoalPileManager.PileTouching"/>): a
/// status line (smoldering, open and how long until it catches, burning and what will be left) and a bar of how far it
/// has charred, or of the burn left. Reads only what a client mirrors, so both sides show the same.
/// </summary>
public static class CharcoalPileReadout
{
    /// <summary>The status line of <paramref name="pile"/>.</summary>
    public static string Detail(CharcoalPile pile)
    {
        var logs = pile.Logs.Count;
        if (pile.Phase == CharcoalPilePhase.Burning)
            return $"Charcoal pile burning: {CharcoalPileManager.CharcoalCount(pile)} of {logs} logs charred, the rest falls to ash";
        if (pile.Open)
        {
            var left = Math.Max(0f, CharcoalConfig.OpenGraceSeconds - pile.OpenSeconds);
            return $"Charcoal pile open to the air: cover every side within {MathF.Ceiling(left):0} s or it catches fire";
        }
        return $"Charcoal pile smoldering under its cover, {logs} log{(logs == 1 ? "" : "s")}";
    }

    /// <summary>The bar of <paramref name="pile"/>: how far it has charred, or while it burns, the burn left.</summary>
    public static List<StationBar> Bars(CharcoalPile pile) =>
        pile.Phase == CharcoalPilePhase.Burning
            ? [new StationBar("Burning", Math.Clamp(pile.BurnLeft / CharcoalConfig.BurnSeconds, 0f, 1f), StationBarKind.Fuel)]
            : [new StationBar($"Charring {pile.Charred * 100f:0}%", pile.Charred, StationBarKind.Progress)];
}
