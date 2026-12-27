namespace VoxelEngine.Config;

/// <summary>Tuning of the pipes (<c>Simulation/Logistics/PipeManager</c>, plans/TODO.md P-20).</summary>
public static class PipeConfig
{
    /// <summary>Seconds between two transfers along every pipe network.</summary>
    public const float TransferSeconds = 0.5f;

    /// <summary>Most items one pulling side moves in one transfer.</summary>
    public const int ItemsPerTransfer = 8;

    /// <summary>Seconds between two transfers along every fluid pipe network (one source block each).</summary>
    public const float FluidTransferSeconds = 1.5f;

    /// <summary>Most milliliters of a cold liquid (creosote) one pulling side moves in one fluid transfer.</summary>
    public const int LiquidMlPerTransfer = 1000;

    /// <summary>The longest network the transfer follows, in pipe cells; a run past it is cut there.</summary>
    public const int MaxNetworkCells = 512;
}
