using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Machines;

/// <summary>How a machine's state line is meant: all is well, it works but wants a look, or it stands still.</summary>
public enum StateTone : byte
{
    Good,
    Warning,
    Bad,
}

/// <summary>
/// The big line on a machine's screen and the plain sentence under it: the reason the simulation gave
/// (<see cref="MachineStatus"/>) in words, and what to do about it. GL-free.
/// </summary>
public readonly record struct MachineStateText(string Title, string Hint, StateTone Tone)
{
    public static MachineStateText Of(MachineView view)
    {
        if (view.Status is not { } status) return new MachineStateText("...", "", StateTone.Good);
        var item = status.ItemId != 0 ? Inventory.DisplayName(status.ItemId) : null;
        return status.Wait switch
        {
            MachineWait.Running => new("RUNNING", Pace(view), StateTone.Good),
            MachineWait.NoPower => new("NO POWER", "Lead a turning shaft to any of its sides.", StateTone.Bad),
            MachineWait.Overloaded => new("TOO LITTLE POWER",
                $"The machines on this shaft need {view.Draw:0.#} and it gives {view.Capacity:0.#}. Add a wheel or a crank, or take a machine off.",
                StateTone.Bad),
            MachineWait.GearsJammed => new("GEARS JAMMED", "The gearboxes on its shaft work against each other. Take one out.", StateTone.Bad),
            MachineWait.NoInput => new("OUT OF INPUT", Feed(view, item), StateTone.Bad),
            MachineWait.MissingPart => new("SOMETHING IS MISSING", $"It still needs {status.Count} {item}.", StateTone.Bad),
            MachineWait.WrongInput => new("NO RECIPE FITS", view.Picked < 0
                ? "No recipe takes what it holds. Take it out with a right-click, without the wrench."
                : $"The recipe does not take {item}. Change it, or take the {item} out with a right-click, without the wrench.",
                StateTone.Bad),
            MachineWait.NoRecipe => new("NO RECIPE PICKED", "Pick what it makes with CHANGE RECIPE.", StateTone.Bad),
            MachineWait.NoWater => new("NO WATER", "Let water touch it, or lead a fluid pipe from water to it.", StateTone.Bad),
            MachineWait.OutputFull => Full(view, item),
            _ => new("SPILLING", $"Nothing takes the {item}, so it falls out on top. Put a chest or a pipe at a PUSH side.",
                StateTone.Warning),
        };
    }

    /// <summary>A side as a sentence names it.</summary>
    public static string SideName(int face) => face switch
    {
        SideRoles.Up => "on top",
        SideRoles.Up + 1 => "below",
        _ => $"on the {SideRoles.FaceNames[face].ToLowerInvariant()} side",
    };

    private static string Pace(MachineView view)
    {
        if (view.Recipe is not { } recipe || view.Speed <= 0f) return "";
        var seconds = view.Seconds / view.Speed;
        var every = seconds is > 0.95f and < 1.05f ? "every second" : $"every {seconds:0.#} seconds";
        return $"Makes {recipe.ResultCount} {Inventory.DisplayName(recipe.ResultId)} {every}.";
    }

    private static string Feed(MachineView view, string? item)
    {
        var what = item ?? "something it can work";
        var lanes = view.Lanes(true);
        if (lanes.Count == 0) return $"Nothing feeds it. Put a chest with {what} at a PULL side.";
        var where = SideName(lanes[0]);
        if (view.Links[lanes[0]].Link == SideLink.Pipe) return $"The pipe {where} brings nothing. Send {what} down it.";
        return lanes[0] < view.Stocks.Count && view.Stocks[lanes[0]].Slots.Count == 0
            ? $"The chest {where} is empty. Put {what} in it."
            : $"The chest {where} has nothing for it. Put {what} in it.";
    }

    private static MachineStateText Full(MachineView view, string? item)
    {
        var lanes = view.Lanes(false);
        if (lanes.Count == 0) return new("OUTPUT FULL", $"The {item} falls out on top.", StateTone.Bad);
        var where = SideName(lanes[0]);
        return view.Links[lanes[0]].Link == SideLink.Pipe
            ? new("PIPE IS BLOCKED", $"The pipe {where} leads nowhere with room. The {item} falls out on top.", StateTone.Bad)
            : new("CHEST IS FULL", $"Take something out of the chest {where}. The {item} falls out on top.", StateTone.Bad);
    }
}
