namespace VoxelEngine.Player.Look;

/// <summary>
/// One choice of a <see cref="LookSlot"/> (<c>assets/data/look/&lt;slot&gt;/&lt;id&gt;.json</c>). It is drawn as a
/// <paramref name="Paint"/> laid over the body's own skin (cloth that hugs the body, in the body's UV layout; armor sits over it
/// like over bare skin), as a <paramref name="Model"/> of its own (hair, a hood, a skirt: groups named after the body parts they
/// move with, at the body's own pivots), as both, or as neither (no beard). The gray texels of both take the slot's color
/// (<see cref="LookTint"/>).
/// </summary>
public sealed record LookStyle(LookSlot Slot, string Id, string Name, int Order, LookImage? Paint, PlayerRig? Model)
{
    /// <summary>The height (blocks, model space) at which a worn cap ends for the hair: an element wholly below it hangs out
    /// under the cap, any other is inside. The caps' neck and cheek plates reach down to 22.55 units, and a lock may
    /// start up to two units higher, hidden in them.</summary>
    public const float CapEdge = 24.5f / 16f;

    /// <summary>What of the style's hair still shows on the head under a cap, or null for nothing.</summary>
    public PlayerRig.RigPart? UnderCap =>
        Slot == LookSlot.Hair && Model != null && Model.Parts.TryGetValue("Head", out var head) ? head.Below(CapEdge) : null;
}
