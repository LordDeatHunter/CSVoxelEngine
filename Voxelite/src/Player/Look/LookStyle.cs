using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>
/// One choice of a <see cref="LookSlot"/> (<c>assets/data/look/&lt;slot&gt;/&lt;id&gt;.json</c>). It is drawn as a
/// <paramref name="Paint"/> laid over the body's own skin (cloth that hugs the body, in the body's UV layout; armor sits over it
/// like over bare skin), as a <paramref name="Model"/> of its own (hair, a hood, a skirt: groups named after the body parts they
/// move with, at the body's own pivots), as both, or as neither (no beard). The gray texels of both take the slot's color
/// (<see cref="LookTint"/>), the pure blue ones its accent.
/// </summary>
public sealed record LookStyle(LookSlot Slot, string Id, string Name, int Order, LookImage? Paint, PlayerRig? Model)
{
    /// <summary>The color the piece comes in until the player picks another; null where the color is the character's own.</summary>
    public Rgba? Color { get; init; }

    /// <summary>Whether the art has texels in the main color: a piece that only lays skin bare (no shoes) has none.</summary>
    public bool TakesColor { get; init; }

    /// <summary>The accent's color until the player picks another, null for a style without accent texels.</summary>
    public Rgba? Accent { get; init; }

    /// <summary>What the accent colors, as the customization page names it ("Soles", "Leggings").</summary>
    public string? AccentName { get; init; }

    /// <summary>Whether it is worn on one eye, which the player picks (<see cref="PlayerLook.EyewearSide"/>).</summary>
    public bool OneEye { get; init; }

    /// <summary>How strongly the model's accent texels glow on their own (the eyes of the night vision visor), 0 for not at all.</summary>
    public float Glow { get; init; }

    /// <summary>The eyes with their lids down; null for eyes drawn shut, which neither blink nor close.</summary>
    public LookLids? Lids { get; init; }

    /// <summary>Whether the pants cover the legs down to the shoes, so that no sock shows.</summary>
    public bool CoversLegs { get; init; }

    /// <summary>What a female character wears in its place, under the same id: a style cut or named for her. Null when it is
    /// the same for both.</summary>
    public LookStyle? Female { get; init; }

    /// <summary>The height (blocks, model space) at which a worn cap ends for the hair: an element wholly below it hangs out
    /// under the cap, any other is inside. The caps' neck and cheek plates reach down to 22.55 units, and a lock may
    /// start up to two units higher, hidden in them.</summary>
    public const float CapEdge = 24.5f / 16f;

    /// <summary>Where a cap ends for eyewear (blocks, model space): what lies wholly under its brow and before its cheek
    /// plates, which begin at z -3.15 units, shows; an element that reaches back past them is the part that goes inside.</summary>
    public const float CapBrow = 27.05f / 16f, CapCheeks = -3f / 16f;

    /// <summary>What of the style's hair or eyewear still shows on the head under a cap, or null for nothing.</summary>
    public PlayerRig.RigPart? UnderCap => Model == null || !Model.Parts.TryGetValue("Head", out var head) ? null : Slot switch
    {
        LookSlot.Hair => head.Below(CapEdge),
        LookSlot.Eyewear => head.Below(CapBrow, CapCheeks),
        _ => null,
    };
}
