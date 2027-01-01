using System.Collections.Generic;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// What the held book's left page shows its holder, GL-free: the thing under study, how far the hold has come and
/// what the study says of it. The picture is inked over the first <see cref="BookConfig.InkShare"/> of a hold and the
/// thing's aspects rise from the page over the rest; a thing already studied (or carrying nothing) shows whole at
/// once. Written by <see cref="BookHold"/> for the local player; another player's page stays blank, since their study
/// is their own.
/// </summary>
public sealed class BookPage
{
    /// <summary>The thing shown, or null for a blank page.</summary>
    public ScanTarget? Target { get; private set; }

    /// <summary>How far the hold has come, 0..1.</summary>
    public float Fill { get; private set; }

    /// <summary>What the page says of <see cref="Target"/>.</summary>
    public BookPageNote Note { get; private set; }

    /// <summary>The aspects <see cref="Target"/> carries.</summary>
    public IReadOnlyList<AspectAmount> Aspects { get; private set; } = [];

    /// <summary>How much of the picture is inked, 0..1.</summary>
    public float Ink => InkAt(Note, Fill);

    /// <summary>How far the aspects have risen from the page, 0..1.</summary>
    public float Rise => RiseAt(Note, Fill);

    /// <summary><see cref="Ink"/> for a note and a fill.</summary>
    public static float InkAt(BookPageNote note, float fill) =>
        note == BookPageNote.Scanning ? MathUtils.Clamp01(fill / BookConfig.InkShare) : 1f;

    /// <summary><see cref="Rise"/> for a note and a fill.</summary>
    public static float RiseAt(BookPageNote note, float fill) => note switch
    {
        BookPageNote.Scanning => MathUtils.Clamp01((fill - BookConfig.InkShare) / (1f - BookConfig.InkShare)),
        BookPageNote.Nothing => 0f,
        _ => 1f,
    };

    /// <summary>Shows <paramref name="target"/> at <paramref name="fill"/> of its hold.</summary>
    public void Show(in ScanTarget target, float fill, BookPageNote note)
    {
        if (Target?.Thing != target.Thing) Aspects = ArcanaSources.ForThing(target.Thing);
        Target = target;
        Fill = MathUtils.Clamp01(fill);
        Note = note;
    }

    /// <summary>Blanks the page.</summary>
    public void Clear()
    {
        Target = null;
        Fill = 0f;
        Aspects = [];
    }
}
