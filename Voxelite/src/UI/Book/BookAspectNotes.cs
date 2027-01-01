using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.UI.Book;

/// <summary>
/// What the Codex Arcana's aspect page writes about one aspect, GL-free, and never more than the study has earned: an
/// unknown aspect is a hint, one in progress its name and count, a learned one its text, its opposite and the fusions
/// it enters once the other side is learned too, and its greater form.
/// </summary>
public static class BookAspectNotes
{
    /// <summary>How far the study of <paramref name="aspect"/> has come. A fusion is in progress from its first
    /// learned parent.</summary>
    public static AspectStage Stage(ArcanaStudy study, ArcanaAspect aspect)
    {
        if (study.Knows(aspect, 1)) return AspectStage.Learned;
        if (aspect.Parents is { } parents)
            return study.Knows(parents.First, 1) || study.Knows(parents.Second, 1) ? AspectStage.InProgress : AspectStage.Unknown;
        return study.Progress(aspect, 1) > 0 ? AspectStage.InProgress : AspectStage.Unknown;
    }

    /// <summary>The lines of <paramref name="aspect"/>'s page.</summary>
    public static List<BookLine> Describe(ArcanaStudy study, ArcanaCatalog catalog, ArcanaAspect aspect)
    {
        var lines = new List<BookLine>();
        switch (Stage(study, aspect))
        {
            case AspectStage.Unknown:
                lines.Add(new BookLine("Unknown", BookLineStyle.Heading));
                lines.Add(new BookLine(Hint(aspect.Group), BookLineStyle.Faint));
                return lines;
            case AspectStage.InProgress:
                lines.Add(new BookLine(aspect.Name, BookLineStyle.Heading));
                lines.Add(aspect.IsFused
                    ? new BookLine("One of the two aspects that meet in it is known.")
                    : new BookLine($"Studied {study.Progress(aspect, 1)} of {aspect.Studies}."));
                lines.Add(new BookLine(aspect.IsFused ? "Learn the other to know it." : "Study more things that carry it.",
                    BookLineStyle.Faint));
                return lines;
        }
        lines.Add(new BookLine(aspect.Name, BookLineStyle.Heading));
        lines.Add(new BookLine(aspect.Description));
        if (aspect.Parents is { } parents)
            lines.Add(new BookLine($"The fusion of {parents.First.Name} and {parents.Second.Name}."));
        if (aspect.Opposite is { } opposite)
            lines.Add(study.Knows(opposite, 1)
                ? new BookLine($"Opposite: {opposite.Name}.")
                : new BookLine("Its opposite is not known yet.", BookLineStyle.Faint));
        AddFusions(study, catalog, aspect, lines);
        if (!aspect.IsFused) AddGreater(study, aspect, lines);
        return lines;
    }

    // The fusions a learned aspect enters: named with a learned partner, counted otherwise
    private static void AddFusions(ArcanaStudy study, ArcanaCatalog catalog, ArcanaAspect aspect, List<BookLine> lines)
    {
        var hidden = 0;
        foreach (var fused in catalog.Fused)
        {
            if (fused.Parents is not { } pair || (pair.First != aspect && pair.Second != aspect)) continue;
            var other = pair.First == aspect ? pair.Second : pair.First;
            if (study.Knows(other, 1)) lines.Add(new BookLine($"With {other.Name}: {fused.Name}."));
            else hidden++;
        }
        if (hidden > 0)
            lines.Add(new BookLine(hidden == 1 ? "It fuses with one aspect not known yet." : $"It fuses with {hidden} aspects not known yet.",
                BookLineStyle.Faint));
    }

    private static void AddGreater(ArcanaStudy study, ArcanaAspect aspect, List<BookLine> lines)
    {
        if (study.Knows(aspect, 2))
        {
            lines.Add(new BookLine($"Greater {aspect.Name}: {aspect.Greater.Text}"));
            return;
        }
        lines.Add(new BookLine($"Greater {aspect.Name}: studied {study.Progress(aspect, 2)} of {aspect.Greater.Studies}.",
            BookLineStyle.Faint));
    }

    private static string Hint(AspectGroup group) => group switch
    {
        AspectGroup.Everyday => "Everyday things carry it. Study what is near at hand.",
        AspectGroup.Force => "A force of the world. Study where it is at work.",
        AspectGroup.Oddity => "Something odd. Few things carry it.",
        AspectGroup.Worldly => "It belongs to a place or a moment. Go and stand in it.",
        _ => "Two aspects meet in it. Learn both.",
    };
}
