namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the arcana works (<c>Simulation/Arcana</c>): the alembic that smelts things into aspect gas, the gas pipes
/// that carry it and the orb table that fills orbs with it. The values are first guesses.
/// </summary>
public static class ArcanaWorksConfig
{
    /// <summary>Gas units an alembic's glass holds, all layers together (four normal orbs' worth).</summary>
    public const int GlassCapacity = 400;

    /// <summary>Seconds of steam one item or block takes to smelt.</summary>
    public const float SmeltSeconds = 6f;

    /// <summary>Most of its one kind of input an alembic holds waiting to smelt.</summary>
    public const int InputCap = 16;

    /// <summary>Seconds between two transfers along every gas pipe network.</summary>
    public const float GasTransferSeconds = 0.5f;

    /// <summary>Most gas units one orb table takes in one transfer.</summary>
    public const int GasUnitsPerTransfer = 5;

    /// <summary>Most empty orbs an orb table holds waiting to be filled.</summary>
    public const int TableEmptyCap = 16;

    /// <summary>Seconds without gas after which an infusion stops: a few transfers, so one that found the pipes busy or the
    /// alembic between two smelts does not end it.</summary>
    public const float InfuseGraceSeconds = 1.6f;

    /// <summary>Seconds between two bubbling sounds of an infusion.</summary>
    public const float InfuseBubbleSeconds = 0.9f;

    /// <summary>Most filled orbs an orb table holds waiting for an item pipe; at the cap it infuses no more.</summary>
    public const int TableFilledCap = 16;

    /// <summary>Seconds a stir's swirl spins the gas column.</summary>
    public const float StirSwirlSeconds = 1.6f;

    /// <summary>Turns the gas column makes over a whole swirl.</summary>
    public const float StirSwirlTurns = 1.5f;

    /// <summary>Time constant (seconds) of the drawn gas easing to what the glass holds: a layer's color and height close
    /// about 95% of the way in three of these. Drawing only; the simulation steps as it does.</summary>
    public const float GasEaseSeconds = 0.12f;
}
