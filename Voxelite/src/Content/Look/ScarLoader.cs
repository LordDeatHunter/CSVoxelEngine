using System;
using System.IO;
using System.Linq;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Content.Look;

/// <summary>Loads the scars (<c>assets/data/look/scars/&lt;id&gt;.json</c>) with their paints under
/// <c>assets/models/player/scars/</c>.</summary>
internal static class ScarLoader
{
    private sealed class ScarDefinition
    {
        public string? Name { get; set; }
        public int Order { get; set; }
        /// <summary>A <see cref="ScarPlace"/> in snake case.</summary>
        public string? Place { get; set; }
        /// <summary>The wearer's side, <c>left</c> or <c>right</c>; none for a place in the middle.</summary>
        public string? Side { get; set; }
    }

    internal static void Load(string assetsRoot)
    {
        var art = Path.Combine(assetsRoot, "models", "player", "scars");
        Scars.Publish([.. ContentFiles.JsonFilesIn(Path.Combine(assetsRoot, "data", "look", "scars"))
            .Select(file => LoadScar(file.Name, file.Path, Path.Combine(art, file.Name + ".png")))
            .OrderBy(scar => scar.Order).ThenBy(scar => scar.Id, StringComparer.Ordinal)]);
    }

    private static Scar LoadScar(string id, string path, string art)
    {
        var definition = ContentFiles.ReadJson<ScarDefinition>(path);
        if (!PlayerLook.IsStyleId(id))
            throw new InvalidOperationException($"'{path}': a scar's id is up to {PlayerLook.MaxStyleLength} of a-z, 0-9, _ and -.");
        if (string.IsNullOrWhiteSpace(definition.Name)) throw new InvalidOperationException($"'{path}' needs a name.");
        var place = Read<ScarPlace>(definition.Place, path) ?? throw new InvalidOperationException($"'{path}' needs a place.");
        var paint = LookLoader.ReadImage(art);
        if (paint.Width != BodySheet.Width || paint.Height != BodySheet.Height)
            throw new InvalidOperationException($"'{art}' is {paint.Width}x{paint.Height}; the body is {BodySheet.Width}x{BodySheet.Height}.");
        return new Scar(id, definition.Name, definition.Order, place, Read<LookSide>(definition.Side, path), paint);
    }

    // "under_eye" is UnderEye
    private static T? Read<T>(string? key, string path) where T : struct, Enum
    {
        if (key == null) return null;
        foreach (var value in Enum.GetValues<T>())
            if (string.Equals(value.ToString(), key.Replace("_", ""), StringComparison.OrdinalIgnoreCase)) return value;
        throw new InvalidOperationException($"'{path}': '{key}' is no {typeof(T).Name}.");
    }
}
