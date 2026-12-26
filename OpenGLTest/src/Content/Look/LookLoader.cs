using System;
using System.IO;
using System.Linq;
using StbImageSharp;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Content.Look;

/// <summary>Loads the character styles (<c>assets/data/look/&lt;slot&gt;/&lt;id&gt;.json</c>) with their art under
/// <c>assets/models/player/&lt;slot&gt;/</c>.</summary>
internal static class LookLoader
{
    private sealed class StyleDefinition
    {
        public string? Name { get; set; }
        public int Order { get; set; }
        /// <summary>Whether the style lays <c>&lt;id&gt;.png</c> over the body's skin.</summary>
        public bool Paint { get; set; }
        /// <summary>Whether the style has a model, <c>&lt;id&gt;.bbmodel</c>.</summary>
        public bool Model { get; set; }
    }

    internal static void Load(string assetsRoot) => LookStyles.Publish(
        [.. PlayerLook.Slots.Select(slot => LoadSlot(assetsRoot, slot))]);

    private static LookStyle[] LoadSlot(string assetsRoot, LookSlot slot)
    {
        var folder = slot.ToString().ToLowerInvariant();
        var art = Path.Combine(assetsRoot, "models", "player", folder);
        var styles = ContentFiles.JsonFilesIn(Path.Combine(assetsRoot, "data", "look", folder))
            .Select(file => LoadStyle(slot, file.Name, file.Path, art))
            .OrderBy(style => style.Order).ThenBy(style => style.Id, StringComparer.Ordinal).ToArray();
        if (Array.TrueForAll(styles, style => style.Id != PlayerLook.Default.Style(slot)))
            throw new InvalidOperationException($"The {slot} styles lack the default '{PlayerLook.Default.Style(slot)}'.");
        return styles;
    }

    private static LookStyle LoadStyle(LookSlot slot, string id, string path, string art)
    {
        var definition = ContentFiles.ReadJson<StyleDefinition>(path);
        if (string.IsNullOrWhiteSpace(definition.Name)) throw new InvalidOperationException($"'{path}' needs a name.");
        if (!PlayerLook.IsStyleId(id))
            throw new InvalidOperationException($"'{path}': a style id is up to {PlayerLook.MaxStyleLength} of a-z, 0-9, _ and -.");
        return new LookStyle(slot, id, definition.Name, definition.Order,
            definition.Paint ? ReadImage(Path.Combine(art, id + ".png")) : null,
            definition.Model ? ReadModel(Path.Combine(art, id + ".bbmodel")) : null);
    }

    private static LookImage ReadImage(string path)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        return new LookImage(image.Data, image.Width, image.Height);
    }

    private static PlayerRig ReadModel(string path)
    {
        var data = BbmodelLoader.Load(path, []);
        if (data.TexturePixels == null) throw new InvalidOperationException($"'{path}' has no texture.");
        foreach (var part in data.Parts.Keys)
            if (Array.IndexOf(PlayerModel.AllParts, part) < 0)
                throw new InvalidOperationException($"'{path}': '{part}' is not a part of the player's body.");
        return PlayerRig.FromBbmodel(data);
    }
}
