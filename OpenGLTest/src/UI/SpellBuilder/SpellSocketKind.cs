namespace VoxelEngine.UI.SpellBuilder;

/// <summary>The sockets of the spell circle, one per role a part plays in a stage.</summary>
public enum SpellSocketKind
{
    /// <summary>The middle of the circle: the stage's element.</summary>
    Element,

    /// <summary>The top of the inner ring: the stage's form (its shape part).</summary>
    Shape,

    /// <summary>The bottom of the inner ring: what happens on hit (its trigger part).</summary>
    Trigger,

    /// <summary>The sides of the inner ring: the stage's modifiers.</summary>
    Modifier,

    /// <summary>The outer ring: the stage's reagents, as many as the staff has sockets.</summary>
    Reagent
}
