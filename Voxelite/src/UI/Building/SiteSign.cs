using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Simulation.Building;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Building;

/// <summary>One part on the sign: its icon (0 for a choice not made yet), its name, how much is in of how much, how much of
/// it the player carries and whether it is the choice they hold.</summary>
public readonly record struct SiteSignRow(ushort Icon, string Name, int Have, int Need, int Carried, bool InHand)
{
    public bool IsFull => Have >= Need;
}

/// <summary>
/// The sign beside a building site while it is looked at, GL-free: every part with how far it is, and what a right-click
/// would do now, read from the very plan the click carries out (<see cref="SiteFill.Plan"/>).
/// </summary>
public sealed record SiteSign(string Title, string Subtitle, IReadOnlyList<SiteSignRow> Rows, string Hint)
{
    // Parts named in the subtitle before the rest are only counted
    private const int NamedParts = 2;

    public static SiteSign Of(BuildingSite site, Inventory inventory, bool creative)
    {
        var moves = SiteFill.Plan(site, inventory, creative);
        List<SiteSignRow> rows = [];
        for (var i = 0; i < site.Recipe.Ingredients.Length; i++)
        {
            var part = site.Recipe.Ingredients[i];
            var held = part.HasAlternatives ? SiteFill.HeldMember(inventory, part) : (ushort)0;
            var icon = !part.HasAlternatives ? part.AcceptedIds[0] : held != 0 ? held : site.MemberIn(i);
            // Another member in hand starts its part over, which the row says before the click does it
            var have = held != 0 && held != site.MemberIn(i) ? 0 : site.CountIn(i);
            rows.Add(new SiteSignRow(icon, icon != 0 ? Inventory.DisplayName(icon) : $"Any {part.Tag}", have, part.Count,
                icon != 0 ? inventory.CountFor(icon) : 0, held != 0));
        }
        return new SiteSign(Inventory.DisplayName(site.Recipe.ResultId),
            site.IsEmpty ? "Bring these parts here" : ToGo(rows), rows, HintOf(site, moves));
    }

    private static string ToGo(List<SiteSignRow> rows)
    {
        var left = rows.Where(r => !r.IsFull).Select(r => $"{r.Need - r.Have} {r.Name}").ToList();
        if (left.Count == 0) return "Every part is in";
        var named = string.Join(", ", left.Take(NamedParts));
        return left.Count > NamedParts ? $"{named} and {left.Count - NamedParts} more to go" : $"{named} to go";
    }

    private static string HintOf(BuildingSite site, List<SiteMove> moves)
    {
        var completes = SiteFill.Completes(site, moves);
        if (moves.Count == 0)
        {
            if (completes) return "Right-click: finish it";
            var choices = site.Recipe.Ingredients.Where((part, i) => part.HasAlternatives && !site.IsFilled(i)).ToList();
            return choices.Count > 0 ? $"Hold the {choices[0].Tag} you want in it" : "Bring the parts it still needs";
        }
        var parts = string.Join(", ", moves.Select(m => $"{m.Count} {Inventory.DisplayName(m.Id)}"));
        return $"Right-click: {(completes ? "finish it with" : moves.Exists(m => m.Swaps) ? "swap in" : "put in")} {parts}";
    }
}
