namespace VoxelEngine.Content.Spells;

/// <summary>Whether a <see cref="SpellRecipe"/> may be cast, and if not, the first rule it breaks.</summary>
public enum SpellVerdict
{
    /// <summary>The recipe follows every rule.</summary>
    Valid,

    /// <summary>The recipe holds no element.</summary>
    MissingElement,

    /// <summary>The recipe holds more than one element.</summary>
    TooManyElements,

    /// <summary>The recipe holds no shape.</summary>
    MissingShape,

    /// <summary>The recipe holds more than one shape.</summary>
    TooManyShapes,

    /// <summary>The recipe holds more than one trigger.</summary>
    TooManyTriggers,

    /// <summary>The recipe holds the same modifier twice.</summary>
    DuplicateModifier,

    /// <summary>The recipe holds the same reagent twice.</summary>
    DuplicateReagent,

    /// <summary>The recipe holds more reagents than the staff has sockets.</summary>
    TooManyReagents,

    /// <summary>A part's tags are all outside the allowed set (the staff tier forbids it).</summary>
    DisallowedPart,

    /// <summary>A stage that another stage follows has no payload trigger to cast it.</summary>
    StageWithoutPayload,

    /// <summary>The last stage carries a payload trigger with no stage behind it.</summary>
    MissingPayloadStage,

    /// <summary>The design holds more stages than the staff (or <see cref="VoxelEngine.Config.SpellConfig.MaxStages"/>) allows.</summary>
    TooManyStages
}
