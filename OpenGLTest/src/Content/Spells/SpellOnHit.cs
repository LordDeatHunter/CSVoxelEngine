namespace VoxelEngine.Content.Spells;

/// <summary>What a trigger part does where its spell lands (its <c>onHit</c> field in the trigger part JSON).</summary>
public enum SpellOnHit
{
    /// <summary>Nothing: every part that is not a trigger.</summary>
    None,

    /// <summary>The element hits every other mob within the trigger's <see cref="SpellPart.Radius"/> of the landing, and the cells around it.</summary>
    Burst,

    /// <summary>The element jumps to the nearest <see cref="SpellPart.Targets"/> other mobs within the trigger's <see cref="SpellPart.Radius"/>.</summary>
    Chain,

    /// <summary>The design's next stage is cast from the landing.</summary>
    Payload,
}
