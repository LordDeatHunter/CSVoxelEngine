namespace VoxelEngine.UI.SpellBuilder;

/// <summary>What a point on the spell workbench lands on.</summary>
public enum SpellBuilderHitKind
{
    /// <summary>Outside the panel.</summary>
    None,

    /// <summary>The panel, on nothing that reacts.</summary>
    Panel,

    /// <summary>The spell circle, between its sockets: where a dragged rune or reagent is dropped.</summary>
    Circle,

    /// <summary>A rune tile on a shelf.</summary>
    Part,

    /// <summary>A held reagent's tile.</summary>
    Reagent,

    /// <summary>A socket of the spell circle.</summary>
    Socket,

    /// <summary>A stage chip.</summary>
    Stage,

    /// <summary>A staff slot button.</summary>
    Slot,

    /// <summary>The BIND button.</summary>
    Bind,

    /// <summary>The CLEAR button.</summary>
    Clear
}
