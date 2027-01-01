namespace VoxelEngine.Simulation.Power;

/// <summary>Why a machine that works recipes is not simply working, as <see cref="MachineManager"/> decided it.</summary>
public enum MachineWait : byte
{
    /// <summary>It works, and what it makes goes where it should.</summary>
    Running,

    /// <summary>Its network has no running source, or none reaches it.</summary>
    NoPower,

    /// <summary>Its network's machines draw more than its sources give, so everything on it stands still.</summary>
    Overloaded,

    /// <summary>The gearboxes on its network disagree.</summary>
    GearsJammed,

    /// <summary>It holds nothing to work.</summary>
    NoInput,

    /// <summary>It holds some of what a unit takes and waits for the rest.</summary>
    MissingPart,

    /// <summary>No recipe, or not the picked one, takes what it holds.</summary>
    WrongInput,

    /// <summary>It crafts only what its player picks, and nobody picked anything.</summary>
    NoRecipe,

    /// <summary>It works only with water at it, and none is.</summary>
    NoWater,

    /// <summary>It works, but the chests and pipes at its pushing sides took no more: the rest falls out on top.</summary>
    OutputFull,

    /// <summary>It works, but nothing stands at a pushing side: what it makes falls out on top.</summary>
    Spilling,
}
