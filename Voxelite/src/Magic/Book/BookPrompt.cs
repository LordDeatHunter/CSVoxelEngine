using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Magic.Book;

/// <summary>The line under the crosshair while the Codex Arcana is held, GL-free: what the book would do with the thing it
/// is pointed at. A thing already studied, or carrying nothing, says so at once; a new one asks for the hold, and a
/// moment says that it is one.</summary>
public static class BookPrompt
{
    /// <summary>The prompt for a thing called <paramref name="name"/>; <paramref name="filling"/> while the hold runs.</summary>
    public static string For(ScanTargetKind kind, string name, ScanVerdict verdict, bool filling) => verdict switch
    {
        ScanVerdict.AlreadyScanned => $"{name}: already studied",
        ScanVerdict.CarriesNothing => $"{name}: nothing to learn",
        _ when filling => $"Studying {name}",
        _ when kind == ScanTargetKind.Moment => $"A moment: {name}. Hold right-click to study it",
        _ => $"Hold right-click to study {name}",
    };
}
