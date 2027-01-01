using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Crafting;

/// <summary>A button of an opened row: item <paramref name="Id"/> for ingredient <paramref name="Ingredient"/> of
/// <paramref name="Recipe"/>. One with <paramref name="Others"/> stands for that many kinds of a tag the player holds none
/// of, and does nothing.</summary>
public sealed record CraftWayButton(UiRect Rect, CraftingRecipe Recipe, int Ingredient, ushort Id, ushort[]? Others = null);

/// <summary>A part of a recipe line that leaves nothing to pick.</summary>
public readonly record struct CraftWayPart(UiRect Rect, int Ingredient, ushort Id);

/// <summary>A line of small text in an opened row: which ingredient the buttons under it are for, or where the recipe is
/// made.</summary>
public readonly record struct CraftWayNote(Vector2 Left, string Text);

/// <summary>One recipe of an opened row.</summary>
public sealed record CraftWay(CraftingRecipe Recipe, float Top, float Height, float FirstLineY,
    IReadOnlyList<CraftWayPart> Parts, IReadOnlyList<CraftWayButton> Buttons, IReadOnlyList<CraftWayNote> Notes);

/// <summary>
/// GL-free geometry of what an opened crafting row shows under itself, in canvas units from its own top-left corner. Each
/// recipe is a line, the ones the stock covers first: how many it makes, the parts that are always the same, then a button for every item the player holds
/// of a part that varies (the ones that cover it first), wrapped into as many lines as they take, and one dull box for the
/// kinds not held. A recipe with several such parts stacks them, each named.
/// </summary>
public sealed class CraftWaysLayout
{
    public const float PartIcon = 34f;

    private const float Pad = 8f;
    private const float MakesWidth = 88f;
    private const float PartPitch = 42f;
    private const float PlusWidth = 20f;
    private const float ButtonHeight = 48f;
    private const float ButtonGap = 6f;
    private const float ButtonMinWidth = 140f;
    private const float ButtonMaxWidth = 170f;
    private const float NoteHeight = 22f;

    public IReadOnlyList<CraftWay> Ways { get; }

    public float Height { get; }

    private CraftWaysLayout(IReadOnlyList<CraftWay> ways, float height)
    {
        Ways = ways;
        Height = height;
    }

    /// <summary>Lays <paramref name="recipes"/> out <paramref name="width"/> wide for what <paramref name="inventory"/>
    /// holds.</summary>
    public static CraftWaysLayout Build(Inventory inventory, IReadOnlyList<CraftingRecipe> recipes, float width)
    {
        var ways = new List<CraftWay>(recipes.Count);
        var top = 0f;
        foreach (var recipe in recipes.OrderBy(r => !CraftOptions.HasMaterials(inventory, r)))
        {
            var way = Line(inventory, recipe, Varying(recipe, recipes), top, width);
            ways.Add(way);
            top += way.Height;
        }
        return new CraftWaysLayout(ways, top);
    }

    private static CraftWay Line(Inventory inventory, CraftingRecipe recipe, int[] varying, float top, float width)
    {
        var parts = new List<CraftWayPart>();
        var buttons = new List<CraftWayButton>();
        var notes = new List<CraftWayNote>();
        var y = top + Pad;
        var firstLine = y + ButtonHeight * 0.5f;
        var x = Pad + MakesWidth;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            if (Array.IndexOf(varying, i) >= 0) continue;
            parts.Add(new CraftWayPart(new UiRect(new Vector2(x + PartPitch * 0.5f, firstLine), new Vector2(PartIcon)), i,
                recipe.Ingredients[i].AcceptedIds[0]));
            x += PartPitch;
        }

        // Too many fixed parts to leave a button its room: the buttons start a line of their own
        var left = x + (parts.Count > 0 ? PlusWidth : 0f);
        if (width - Pad - left < ButtonMinWidth)
        {
            left = Pad * 3f;
            y += ButtonHeight + ButtonGap;
        }
        var room = width - Pad - left;
        var columns = Math.Max(1, (int)((room + ButtonGap) / (ButtonMinWidth + ButtonGap)));
        var size = new Vector2(MathF.Min(ButtonMaxWidth, (room + ButtonGap) / columns - ButtonGap), ButtonHeight);
        foreach (var index in varying)
        {
            if (varying.Length > 1)
            {
                notes.Add(new CraftWayNote(new Vector2(left, y + NoteHeight * 0.5f), $"{NameOf(recipe.Ingredients[index])}:"));
                y += NoteHeight;
            }
            var at = 0;
            foreach (var (id, others) in Members(inventory, recipe.Ingredients[index]))
            {
                var corner = new Vector2(left + at % columns * (size.X + ButtonGap), y + at / columns * (ButtonHeight + ButtonGap));
                buttons.Add(new CraftWayButton(UiRect.FromTopLeft(corner, size), recipe, index, id, others));
                at++;
            }
            y += (at + columns - 1) / columns * (ButtonHeight + ButtonGap);
        }
        y -= ButtonGap;
        if (!InventoryCrafting.HasStation(inventory, recipe))
        {
            notes.Add(new CraftWayNote(new Vector2(Pad, y + NoteHeight * 0.5f), $"made {Interaction.CraftingStations.Where(recipe)}"));
            y += NoteHeight;
        }
        return new CraftWay(recipe, top, y + Pad - top, firstLine, parts, buttons, notes);
    }

    /// <summary>The button under <paramref name="point"/> (from the layout's top-left corner), if any.</summary>
    public CraftWayButton? ButtonAt(Vector2 point) =>
        Ways.SelectMany(way => way.Buttons).FirstOrDefault(button => button.Rect.Contains(point));

    /// <summary>What a tag ingredient is called: its tag in words.</summary>
    public static string NameOf(CraftingRecipe.Ingredient ingredient) =>
        ingredient.IsTag ? ingredient.Tag!.Replace('_', ' ') : Inventory.DisplayName(ingredient.Id);

    // The ingredients that get buttons: every one with a choice of items, else the one that sets this recipe apart
    private static int[] Varying(CraftingRecipe recipe, IReadOnlyList<CraftingRecipe> all)
    {
        var tags = Enumerable.Range(0, recipe.Ingredients.Length).Where(i => recipe.Ingredients[i].HasAlternatives).ToArray();
        if (tags.Length > 0) return tags;
        var own = Array.FindIndex(recipe.Ingredients, i => all.Any(other =>
            other != recipe && !Array.Exists(other.Ingredients, o => o.Accepts(i.AcceptedIds[0]))));
        return [own >= 0 ? own : recipe.Ingredients.Length - 1];
    }

    // The items that cover the ingredient, the ones held short of it, then the ones not held, as one when there are several
    private static IEnumerable<(ushort Id, ushort[]? Others)> Members(Inventory inventory, CraftingRecipe.Ingredient ingredient)
    {
        int Held(ushort id) => InventoryCrafting.StockOf(inventory, ingredient, id);
        foreach (var id in ingredient.AcceptedIds.Where(id => Held(id) > 0).OrderBy(id => Held(id) < ingredient.Units))
            yield return (id, null);
        var others = ingredient.AcceptedIds.Where(id => Held(id) == 0).ToArray();
        if (others.Length > 0) yield return (others[0], others.Length > 1 ? others : null);
    }
}
