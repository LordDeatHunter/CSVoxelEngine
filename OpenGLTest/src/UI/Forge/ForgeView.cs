using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Forge;

/// <summary>
/// A work station's recipe list (the anvil's forge list, the leather table's patterns) or a smeltery's metal list
/// (<see cref="Kind"/>), GL-free: whether it is up, the station it was opened on, the stack that station holds and the
/// recipes offered for it (<see cref="WorkStationManager.Offered"/>: only that input's, and only those the stack
/// covers; a pool station's every recipe, priced in its one material), or the smeltery's molten metals and its pick, and the pointer for the hover look. What a click does to the world is <c>ForgeInput</c>, what is drawn
/// <c>ForgeRenderer</c>. Owned by <c>ForgeInput</c>; main thread only.
/// </summary>
public sealed class ForgeView
{
    // Whether Show has run since Open, so an unchanged stack never rebuilds the cards
    private bool _shown;

    /// <summary>Whether the list is up (it owns the mouse while it is).</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Whether it lists a work station's recipes or a smeltery's metals.</summary>
    public ForgeListKind Kind { get; private set; }

    /// <summary>A smeltery's molten metals, in the order the cards show them (<see cref="ForgeListKind.Metals"/>).</summary>
    public IReadOnlyList<CrucibleMetal> Metals { get; private set; } = [];

    /// <summary>The smeltery's picked metal, 0 for none; its card is marked.</summary>
    public byte SelectedMaterial { get; private set; }

    /// <summary>How many cards the list holds, of either kind.</summary>
    public int CardCount => Kind == ForgeListKind.Metals ? Metals.Count : Recipes.Count;

    /// <summary>The station it was opened on.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    /// <summary>The station's recipe folder, null until <see cref="Show"/>.</summary>
    public string? Station { get; private set; }

    /// <summary>Whether the station keeps its input as a pool (<see cref="WorkStationProfile.Pool"/>): its cards list
    /// every recipe, and the ones the pool cannot pay for yet are marked.</summary>
    public bool Pool { get; private set; }

    /// <summary>Whether an empty hand works the station (<see cref="WorkStationProfile.BareHanded"/>).</summary>
    public bool BareHanded { get; private set; }

    /// <summary>The station block's display name, for the title.</summary>
    public string Title { get; private set; } = "";

    /// <summary>The input stacked on that station, 0 for none.</summary>
    public ushort InputId { get; private set; }

    /// <summary>How many of <see cref="InputId"/> are stacked.</summary>
    public int InputCount { get; private set; }

    /// <summary>The result of the recipe already picked on the station, 0 for none; its card is marked.</summary>
    public ushort SelectedResultId { get; private set; }

    /// <summary>The recipes the stack can make, in the order the cards show them.</summary>
    public IReadOnlyList<WorkRecipe> Recipes { get; private set; } = [];

    /// <summary>The input the cards price their recipes in: the stack's, or a pool station's one material even while
    /// the pool is empty. 0 when there is neither.</summary>
    public ushort PricedInputId => InputId != 0 ? InputId : Recipes.Count > 0 ? Recipes[0].InputId : (ushort)0;

    /// <summary>The second input stacked beside the stack (a chain piece's lining), 0 for none.</summary>
    public ushort ExtraId { get; private set; }

    /// <summary>How many of <see cref="ExtraId"/> are stacked.</summary>
    public int ExtraCount { get; private set; }

    /// <summary>Whether the stack shown pays for <paramref name="recipe"/>, its second input included.</summary>
    public bool Affords(WorkRecipe recipe) => InputId == recipe.InputId && InputCount >= recipe.InputCount
                                              && (recipe.ExtraId == 0
                                                  || (ExtraId == recipe.ExtraId && ExtraCount >= recipe.ExtraCount));

    /// <summary>The pointer in canvas units, for the hover look; null when there is none.</summary>
    public Vector2? Hover { get; set; }

    /// <summary>The list's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>Opens the list on the station at <paramref name="cell"/>; its stack arrives with <see cref="Show"/>.</summary>
    public void Open((int X, int Y, int Z) cell, ForgeListKind kind = ForgeListKind.Recipes)
    {
        IsOpen = true;
        Kind = kind;
        Metals = [];
        SelectedMaterial = 0;
        Cell = cell;
        InputId = 0;
        InputCount = 0;
        ExtraId = 0;
        ExtraCount = 0;
        Station = null;
        Pool = false;
        BareHanded = false;
        Title = "";
        SelectedResultId = 0;
        Recipes = [];
        _shown = false;
    }

    /// <summary>Shows the station's current stack, its second input and its pick; the cards are rebuilt only when the
    /// stack changed.</summary>
    public void Show(WorkStationProfile profile, string title, ushort inputId, int count, ushort selectedResultId,
        ushort extraId = 0, int extraCount = 0)
    {
        SelectedResultId = selectedResultId;
        Title = title;
        ExtraId = extraId;
        ExtraCount = extraCount;
        var station = profile.Recipes;
        if (_shown && station == Station && inputId == InputId && count == InputCount) return;
        _shown = true;
        Station = station;
        Pool = profile.Pool;
        BareHanded = profile.BareHanded;
        InputId = inputId;
        InputCount = count;
        Recipes = WorkStationManager.Offered(station, inputId, count);
    }

    /// <summary>Shows a smeltery's molten metals (pending charge is not listed: only molten metal pours) and its pick.</summary>
    public void ShowMetals(string title, CrucibleComponent contents, byte selectedMaterial)
    {
        Title = title;
        SelectedMaterial = selectedMaterial;
        var molten = new List<CrucibleMetal>();
        foreach (var metal in contents.Metals)
            if (metal.MoltenMl > 0) molten.Add(metal);
        Metals = molten;
        _shown = true;
    }

    /// <summary>Puts the list down.</summary>
    public void Close()
    {
        IsOpen = false;
        Hover = null;
    }
}
