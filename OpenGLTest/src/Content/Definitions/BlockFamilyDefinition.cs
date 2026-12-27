using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/block_families/&lt;family&gt;.json</c>: one template that makes a set of parts for
/// every rock in a list, so a new rock is one line (<see cref="Blocks.BlockFamilyExpander"/>). Each made block is
/// the <see cref="Template"/>'s fields, then its part's, then what it takes from its rock: the display name, the
/// rock's own tile in the part model's <see cref="Textures"/> variables, the rock's sound, tool and tier, its hardness
/// times <see cref="HardnessShare"/>, its <c>material</c>, <c>emissive</c> and <c>flammable</c>, and what mining the
/// rock drops, unless the family <see cref="DropsItself"/>. A "rock" is any block the parts are cut from: the cave
/// formations' stones, or the stone, planks and roof tiles a building set makes slabs and stairs of.
/// </summary>
public sealed class BlockFamilyDefinition
{
    /// <summary>Block fields every part of every rock shares.</summary>
    public JsonObject? Template { get; set; }

    /// <summary>The texture variables of the part models that the rock's own tile fills.</summary>
    public string[]? Textures { get; set; }

    /// <summary>Whether a mined part drops itself (a slab the player built) instead of what its rock drops. Omitted is
    /// false.</summary>
    public bool? DropsItself { get; set; }

    /// <summary>A part's hardness as a share of its rock's; omitted is 1.</summary>
    public float? HardnessShare { get; set; }

    /// <summary>The parts by key (a made block is named its rock's prefix plus the key): each part's own block
    /// fields, with <c>model</c> the parent model's name and <c>label</c> the name it shows after the rock's.</summary>
    public Dictionary<string, JsonObject>? Parts { get; set; }

    /// <summary>The rocks the family is made for, one line each.</summary>
    public List<RockDefinition>? Rocks { get; set; }

    /// <summary>Blocks that are no rock themselves but sit inside one (ores, crystals, glowing accents): a reader of
    /// the family borrows the rock round them. By tag and by name.</summary>
    public EmbeddedDefinition? Embedded { get; set; }

    /// <summary>One rock of the family.</summary>
    public sealed class RockDefinition
    {
        /// <summary>The rock block's name.</summary>
        public string? Rock { get; set; }

        /// <summary>What the made blocks' names start with; omitted is the rock's name and an underscore. The plain
        /// stone set names it empty, so its parts keep their old names.</summary>
        public string? Prefix { get; set; }

        /// <summary>The words the display names start with; omitted is the rock's own name.</summary>
        public string? Label { get; set; }

        /// <summary>The keys of the parts made for this rock; omitted is all of them.</summary>
        public string[]? Parts { get; set; }
    }

    /// <summary>See <see cref="Embedded"/>.</summary>
    public sealed class EmbeddedDefinition
    {
        public List<string>? Tags { get; set; }
        public List<string>? Blocks { get; set; }
    }
}
