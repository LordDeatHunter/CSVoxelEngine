using System;
using System.IO;
using System.Linq;
using StbImageSharp;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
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
        /// <summary>The color the piece comes in, as hex.</summary>
        public string? Color { get; set; }
        /// <summary>The color its accent comes in, as hex, for art with pure blue texels.</summary>
        public string? Accent { get; set; }
        /// <summary>What the accent colors, for the customization page.</summary>
        public string? AccentName { get; set; }
        /// <summary>Whether the eyewear is worn on one eye.</summary>
        public bool OneEye { get; set; }
        /// <summary>How strongly the model's accent glows on its own; omitted for not at all.</summary>
        public float? Glow { get; set; }
        /// <summary>Whether the eyes are drawn open and have <c>&lt;id&gt;_half.png</c> and <c>&lt;id&gt;_shut.png</c>, their
        /// lids down.</summary>
        public bool Lids { get; set; }
        /// <summary>Whether one of the eyes is always closed, as <c>&lt;id&gt;_wink.png</c> draws it.</summary>
        public bool Winks { get; set; }
        /// <summary>Whether the pants cover the legs down to the shoes.</summary>
        public bool CoversLegs { get; set; }
        /// <summary>The style as a female character wears it, its art in <c>&lt;id&gt;_female.*</c>.</summary>
        public StyleDefinition? Female { get; set; }
    }

    private const string FemaleArt = "_female";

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
        if (!PlayerLook.IsStyleId(id))
            throw new InvalidOperationException($"'{path}': a style id is up to {PlayerLook.MaxStyleLength} of a-z, 0-9, _ and -.");
        var style = BuildStyle(slot, id, definition, path, Path.Combine(art, id));
        if (definition.Female is not { } female) return style;
        female.Order = definition.Order;
        return style with { Female = BuildStyle(slot, id, female, path, Path.Combine(art, id + FemaleArt)) };
    }

    private static LookStyle BuildStyle(LookSlot slot, string id, StyleDefinition definition, string path, string art)
    {
        if (string.IsNullOrWhiteSpace(definition.Name)) throw new InvalidOperationException($"'{path}' needs a name.");
        if (definition.Accent != null && LookColors.AccentOf(slot) == null)
            throw new InvalidOperationException($"'{path}': {slot} art has no accent.");
        if (definition.OneEye && slot != LookSlot.Eyewear)
            throw new InvalidOperationException($"'{path}': only eyewear is worn on one eye.");
        if (definition.Glow != null && (!definition.Model || definition.Accent == null))
            throw new InvalidOperationException($"'{path}': only the accent of a model glows.");
        if (definition.Lids && (slot != LookSlot.Eyes || !definition.Paint))
            throw new InvalidOperationException($"'{path}': only painted eyes have lids.");
        if (definition.Winks && !definition.Lids) throw new InvalidOperationException($"'{path}': eyes that wink need lids.");
        var paint = definition.Paint ? ReadImage(art + ".png") : null;
        var model = definition.Model ? ReadModel(art + ".bbmodel") : null;
        return new LookStyle(slot, id, definition.Name, definition.Order, paint, model)
        {
            TakesColor = LookTint.TakesColor(paint?.Pixels) || LookTint.TakesColor(model?.TexturePixels),
            Color = ReadColor(definition.Color, path),
            Accent = ReadColor(definition.Accent, path),
            AccentName = definition.AccentName,
            OneEye = definition.OneEye,
            Glow = definition.Glow is { } glow ? BlockSchemaParser.ParseEmissiveStrength(glow, path) : 0f,
            Lids = definition.Lids
                ? new LookLids(ReadImage(art + "_half.png"), ReadImage(art + "_shut.png"), definition.Winks ? ReadImage(art + "_wink.png") : null)
                : null,
            CoversLegs = definition.CoversLegs,
        };
    }

    private static Rgba? ReadColor(string? hex, string path)
    {
        if (hex == null) return null;
        return HexColor.TryParse(hex, out var color) ? color : throw new InvalidOperationException($"'{path}': '{hex}' is no color.");
    }

    internal static LookImage ReadImage(string path)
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
