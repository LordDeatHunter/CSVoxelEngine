namespace VoxelEngine.Player.Look;

/// <summary>
/// One choice of a <see cref="LookSlot"/> (<c>assets/data/look/&lt;slot&gt;/&lt;id&gt;.json</c>). It is drawn as a
/// <paramref name="Paint"/> laid over the body's own skin (cloth that hugs the body, in the body's UV layout; armor sits over it
/// like over bare skin), as a <paramref name="Model"/> of its own (hair, a hood, a skirt: groups named after the body parts they
/// move with, at the body's own pivots), as both, or as neither (no beard). The gray texels of both take the slot's color
/// (<see cref="LookTint"/>).
/// </summary>
public sealed record LookStyle(LookSlot Slot, string Id, string Name, int Order, LookImage? Paint, PlayerRig? Model);
