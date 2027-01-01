using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Building;

/// <summary>
/// One big machine being built in the world (<see cref="CraftingRecipe.BuiltAtSite"/>): the recipe it follows and the
/// parts brought to it so far. Counted parts are kept by id; a part that carries something of its own (a charged battery)
/// is kept as the very instance, so taking the site down gives back exactly what went in. A client's mirror holds counts
/// only. GL-free.
/// </summary>
public sealed class BuildingSite(CraftingRecipe recipe)
{
    private readonly SortedDictionary<ushort, int> _counts = new();
    private readonly List<ItemStack> _instances = [];

    /// <summary>What is being built, and from what.</summary>
    public CraftingRecipe Recipe { get; } = recipe;

    /// <summary>Whether nothing has been brought to it.</summary>
    public bool IsEmpty => _counts.Count == 0 && _instances.Count == 0;

    /// <summary>The counted parts in it.</summary>
    public IReadOnlyDictionary<ushort, int> Counts => _counts;

    /// <summary>The parts in it that are instances of their own.</summary>
    public IReadOnlyList<ItemStack> Instances => _instances;

    /// <summary>How many of <paramref name="id"/> are in it.</summary>
    public int CountOf(ushort id) => _counts.GetValueOrDefault(id) + _instances.Count(s => s.DefinitionId == id);

    /// <summary>How many units of the recipe's part <paramref name="index"/> are in it, of whatever fits there.</summary>
    public int CountIn(int index) => Recipe.Ingredients[index].AcceptedIds.Sum(CountOf);

    /// <summary>Whether part <paramref name="index"/> is all there.</summary>
    public bool IsFilled(int index) => CountIn(index) >= Recipe.Ingredients[index].Count;

    /// <summary>Whether every part is all there.</summary>
    public bool IsComplete => Enumerable.Range(0, Recipe.Ingredients.Length).All(IsFilled);

    /// <summary>What part <paramref name="index"/> is made of so far, or 0 while none of it is in.</summary>
    public ushort MemberIn(int index) => Recipe.Ingredients[index].AcceptedIds.FirstOrDefault(id => CountOf(id) > 0);

    internal void Put(ushort id, int count)
    {
        if (count > 0) _counts[id] = _counts.GetValueOrDefault(id) + count;
    }

    internal void Put(ItemStack stack) => _instances.Add(stack);

    /// <summary>Takes up to <paramref name="count"/> of <paramref name="id"/> out for good, spent.</summary>
    internal void Spend(ushort id, int count)
    {
        var counted = System.Math.Min(count, _counts.GetValueOrDefault(id));
        if (counted > 0 && (_counts[id] -= counted) == 0) _counts.Remove(id);
        for (var left = count - counted; left > 0 && _instances.FindIndex(s => s.DefinitionId == id) is >= 0 and var at; left--)
            _instances.RemoveAt(at);
    }

    /// <summary>Takes every unit of the ids <paramref name="which"/> picks out of it, for the caller to hand on.</summary>
    internal (List<(ushort Id, int Count)> Counted, List<ItemStack> Instances) TakeOut(System.Func<ushort, bool> which)
    {
        var counted = _counts.Where(c => which(c.Key)).Select(c => (c.Key, c.Value)).ToList();
        foreach (var (id, _) in counted) _counts.Remove(id);
        var instances = _instances.FindAll(s => which(s.DefinitionId));
        _instances.RemoveAll(s => which(s.DefinitionId));
        return (counted, instances);
    }
}
