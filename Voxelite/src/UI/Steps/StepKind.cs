namespace VoxelEngine.UI.Steps;

/// <summary>How a step gets its thing, as far as the steps to an item treat it differently.</summary>
public enum StepKind
{
    /// <summary>Broken out of the world or picked off a plant.</summary>
    Gather,

    /// <summary>Left by a creature, or drawn from one or from a tree.</summary>
    Creature,

    /// <summary>Found in a chest, told only when there is no other way.</summary>
    Found,

    /// <summary>Nothing the data knows: the step names the thing and says no more.</summary>
    Unknown,

    /// <summary>Made by hand or at a station a hand works.</summary>
    Make,

    /// <summary>Made by a machine that needs power.</summary>
    Machine,

    /// <summary>Molten metals joined into another in a smeltery.</summary>
    Alloy,
}
