namespace VoxelEngine.UI.AmountMenu;

/// <summary>How much of a stack a click on its row, or Q over it, moves in the [E] panel (<see cref="StackShares.Of"/>).</summary>
public enum StackShare : byte
{
    /// <summary>One unit.</summary>
    One,

    /// <summary>The whole stack at once (Shift).</summary>
    All,

    /// <summary>What the "how many?" popup answers (Ctrl).</summary>
    Ask,
}
