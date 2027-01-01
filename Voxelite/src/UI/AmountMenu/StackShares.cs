namespace VoxelEngine.UI.AmountMenu;

/// <summary>The one reading of the modifier keys over a stack, shared by every container's rows and Q in the [E] panel.</summary>
public static class StackShares
{
    /// <summary>Shift means the whole stack, Ctrl asks how many, neither means one unit; with both held shift wins.</summary>
    public static StackShare Of(bool shift, bool ctrl) => shift ? StackShare.All : ctrl ? StackShare.Ask : StackShare.One;
}
