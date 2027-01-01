using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.UI.Machines;

/// <summary>
/// What a machine's screen shows, GL-free: the machine and what it does or waits for, what stands against each side
/// (<see cref="SideRoles.Faces"/> order) with its role and what its chests hold, the recipe, what it holds and how fast it
/// turns; and the player's own choices on it, the side picked for the role buttons and whether the recipes are up. Filled every
/// frame by <c>MachineScreenInput</c>, drawn by <c>MachineScreenRenderer</c>. Main thread only.
/// </summary>
public sealed class MachineView
{
    public MachineKind Kind { get; set; }

    public ushort BlockId { get; set; }

    public string Name { get; set; } = "";

    /// <summary>What it does or waits for, or null until the server's first word of it.</summary>
    public MachineStatus? Status { get; set; }

    public SideRole[] Roles { get; } = new SideRole[6];

    /// <summary>What stands against each side: whether it trades with it, and the block (0 for air).</summary>
    public (SideLink Link, ushort BlockId)[] Links { get; } = new (SideLink, ushort)[6];

    public IReadOnlyList<SideStock> Stocks { get; set; } = [];

    public IReadOnlyList<MachineRecipe> Recipes { get; set; } = [];

    /// <summary>The picked recipe, an index into <see cref="Recipes"/>, or -1 for auto.</summary>
    public int Picked { get; set; } = -1;

    /// <summary>The recipe picked, or on auto the one that takes what it holds; null for none yet.</summary>
    public MachineRecipe? Recipe { get; set; }

    public IReadOnlyList<(ushort Id, int Count)> Held { get; set; } = [];

    /// <summary>How far the unit being worked is, 0..1.</summary>
    public float Progress { get; set; }

    /// <summary>The seconds a unit takes at speed 1, the speed it turns at, and its network's load.</summary>
    public float Seconds { get; set; }
    public float Speed { get; set; }
    public float Draw { get; set; }
    public float Capacity { get; set; }

    /// <summary>Whether water reaches a machine that needs it; null for one that does not.</summary>
    public bool? Watered { get; set; }

    /// <summary>The side the role buttons set.</summary>
    public int Selected { get; set; }

    /// <summary>Whether the recipe grid is up in place of the machine.</summary>
    public bool RecipeMode { get; set; }

    /// <summary>The sides with a chest or pipe that the machine takes from (<paramref name="input"/>) or gives to.</summary>
    public List<int> Lanes(bool input)
    {
        var lanes = new List<int>();
        for (var face = 0; face < Links.Length; face++)
            if (Links[face].Link != SideLink.None
                && (Roles[face] == SideRole.Both || Roles[face] == (input ? SideRole.Input : SideRole.Output)))
                lanes.Add(face);
        return lanes;
    }

    /// <summary>Each thing a unit takes: the item, how many, and how many are at hand (in the machine, or for a machine that
    /// holds nothing in the chests it takes from).</summary>
    public List<(ushort Id, int Need, int Have)> Parts()
    {
        if (Recipe is not { } recipe) return [];
        if (recipe.Ingredients is { } needs)
            return needs.Select(n => (n.AcceptedIds[0], n.IsTool ? 1 : n.Count, InChests(n.Accepts))).ToList();
        if (recipe.Mix is { } mix)
            return mix.Select(p => (p.Id, p.Count, Held.Where(h => h.Id == p.Id).Sum(h => h.Count))).ToList();
        var input = Held.FirstOrDefault(h => recipe.Accepts(h.Id));
        return [(input.Id != 0 ? input.Id : recipe.InputIds[0], recipe.InputCount, input.Count)];
    }

    /// <summary>Whether the machine has a use for <paramref name="id"/> now.</summary>
    public bool Wants(ushort id)
    {
        if (Recipe is not { } recipe) return Picked < 0 && Recipes.Any(r => r.Accepts(id));
        return recipe.Ingredients?.Any(n => n.Accepts(id)) ?? recipe.Accepts(id);
    }

    private int InChests(System.Func<ushort, bool> accepts) => Lanes(true)
        .Where(face => face < Stocks.Count)
        .SelectMany(face => Stocks[face].Slots)
        .Where(slot => accepts(slot.Id))
        .Sum(slot => slot.Count);
}
