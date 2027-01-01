using System.Collections.Generic;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of a Minecraft Java block model — what BlockBench exports. Only the fields the
/// engine bakes are declared (plus the engine's own <c>parts</c>); <c>display</c>, <c>gui_light</c>, <c>ambientocclusion</c> and
/// <c>tintindex</c> are accepted and ignored.
/// </summary>
public sealed class ModelDefinition
{
    /// <summary>Model this one inherits from, e.g. <c>"block/cube_all"</c>.</summary>
    public string? Parent { get; set; }

    /// <summary>Texture variables; values are texture names or <c>#refs</c> into the parent.</summary>
    public Dictionary<string, string>? Textures { get; set; }

    /// <summary>Boxes making up the model. A child that declares any element replaces the
    /// parent's list wholesale, exactly like Minecraft.</summary>
    public List<ElementDefinition>? Elements { get; set; }

    /// <summary>The model's moving parts by name (an engine extension): an element that names one
    /// (<see cref="ElementDefinition.Part"/>) is drawn moving by the part pass instead of standing in the chunk. A
    /// child's entry replaces its parent's of the same name.</summary>
    public Dictionary<string, PartDefinition>? Parts { get; set; }

    /// <summary>One box of a model, in 0..16 model space.</summary>
    public sealed class ElementDefinition
    {
        public float[]? From { get; set; }
        public float[]? To { get; set; }
        public RotationDefinition? Rotation { get; set; }

        /// <summary>Whether the box takes directional shading; default true.</summary>
        public bool? Shade { get; set; }

        /// <summary>The moving part of <see cref="ModelDefinition.Parts"/> this box belongs to; null for a box that
        /// stands still.</summary>
        public string? Part { get; set; }

        public Dictionary<string, FaceDefinition>? Faces { get; set; }
    }

    /// <summary>
    /// One moving part (<c>Content/Models/ModelPart</c>): <c>motion</c> is <c>"turn"</c> (the default), <c>"slide"</c>,
    /// <c>"rock"</c>, <c>"squeeze"</c> or <c>"grow"</c>, about or along <c>axis</c> (<c>"x"</c>, <c>"y"</c> or <c>"z"</c>, the default)
    /// through <c>origin</c> (0..16 like an element; the middle of the cell by default). <c>drive</c> is
    /// <c>"network"</c> (the default: it moves whenever the power network turns) or <c>"work"</c> (only through the
    /// machine's own work cycle); a grow takes <c>"load"</c> or <c>"unit"</c> instead (how much material a spinning wheel
    /// or a loom holds, how far it is worked) and stands at that share of its length from its origin. A turn goes <c>ratio</c> times round for each turn or cycle of its drive; the others
    /// go <c>travel</c> out and back (sixteenths for a slide, degrees for a rock, a share of the length for a squeeze)
    /// along <c>curve</c> (<c>"crank"</c>, <c>"sine"</c>, <c>"hammer"</c>, <c>"stamp"</c>, <c>"puff"</c>,
    /// <c>"press"</c>), <c>ratio</c> cycles for each of the drive's, the authored pose standing <c>offset</c> (0..1)
    /// into the curve.
    /// </summary>
    public sealed class PartDefinition
    {
        public string? Motion { get; set; }
        public string? Axis { get; set; }
        public float[]? Origin { get; set; }
        public float? Ratio { get; set; }
        public float? Travel { get; set; }
        public string? Drive { get; set; }
        public string? Curve { get; set; }
        public float? Offset { get; set; }
        public float? Rest { get; set; }
    }

    /// <summary>One textured side of an element.</summary>
    public sealed class FaceDefinition
    {
        /// <summary><c>[u1, v1, u2, v2]</c> in 0..16; derived from the box when omitted.</summary>
        public float[]? Uv { get; set; }

        /// <summary>Texture variable reference, e.g. <c>"#side"</c>, or a bare texture name.</summary>
        public string? Texture { get; set; }

        /// <summary>Side of the cell this face is culled against, or null for never.</summary>
        public string? Cullface { get; set; }

        /// <summary>Texture rotation in degrees: 0, 90, 180 or 270.</summary>
        public int? Rotation { get; set; }
    }

    /// <summary>Rotation of an element about one axis, in Minecraft's restricted form.</summary>
    public sealed class RotationDefinition
    {
        public float[]? Origin { get; set; }
        public string? Axis { get; set; }
        public float Angle { get; set; }

        /// <summary>Scale the box back out so rotated faces still meet their neighbors.</summary>
        public bool? Rescale { get; set; }
    }
}
