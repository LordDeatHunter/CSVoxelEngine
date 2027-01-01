using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Models;

/// <summary>
/// Compiles a model's <c>parts</c> object (<see cref="ModelDefinition.PartDefinition"/>) into <see cref="ModelPart"/>s
/// for <see cref="ModelBaker"/>, refusing anything it cannot read with an error that names the model.
/// </summary>
internal static class ModelPartParser
{
    /// <summary>The parts of <paramref name="model"/>, in name order so an index means the same on every run; empty
    /// for a model without any.</summary>
    internal static ModelPart[] Parse(BlockModel model)
    {
        if (model.Parts is not { Count: > 0 } definitions) return [];
        var names = new List<string>(definitions.Keys);
        names.Sort(StringComparer.Ordinal);
        var parts = new ModelPart[names.Count];
        for (var i = 0; i < parts.Length; i++)
            parts[i] = Compile(names[i], definitions[names[i]], model.Source);
        return parts;
    }

    /// <summary>The index of the part an element names, or -1 for an element that names none.</summary>
    internal static int IndexOf(ModelPart[] parts, string? name, string source)
    {
        if (name == null) return -1;
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Name == name)
                return i;
        throw new InvalidOperationException($"Model '{source}' has an element of part '{name}', which its parts do not list.");
    }

    private static ModelPart Compile(string name, ModelDefinition.PartDefinition definition, string source)
    {
        var motion = definition.Motion switch
        {
            null or "turn" => PartMotion.Turn,
            "slide" => PartMotion.Slide,
            "rock" => PartMotion.Rock,
            "squeeze" => PartMotion.Squeeze,
            "grow" => PartMotion.Grow,
            _ => throw Bad(source, name, $"motion '{definition.Motion}'; expected turn, slide, rock, squeeze or grow"),
        };
        var axis = definition.Axis switch
        {
            "x" => 0,
            "y" => 1,
            null or "z" => 2,
            _ => throw Bad(source, name, $"axis '{definition.Axis}'; expected x, y or z"),
        };
        var drive = definition.Drive switch
        {
            null or "network" => PartDrive.Network,
            "work" => PartDrive.Work,
            "load" => PartDrive.Load,
            "unit" => PartDrive.Unit,
            _ => throw Bad(source, name, $"drive '{definition.Drive}'; expected network, work, load or unit"),
        };
        if ((motion == PartMotion.Grow) != (drive is PartDrive.Load or PartDrive.Unit))
            throw Bad(source, name, "a grow without the load or unit drive, or one of those without a grow");
        var curve = definition.Curve switch
        {
            null or "crank" => PartCurve.Crank,
            "sine" => PartCurve.Sine,
            "hammer" => PartCurve.Hammer,
            "stamp" => PartCurve.Stamp,
            "puff" => PartCurve.Puff,
            "press" => PartCurve.Press,
            _ => throw Bad(source, name, $"curve '{definition.Curve}'; expected crank, sine, hammer, stamp, puff or press"),
        };
        if (definition.Origin is { Length: not 3 })
            throw Bad(source, name, $"an origin of {definition.Origin.Length} values; expected 3");
        var origin = definition.Origin is { } o ? new Vector3(o[0], o[1], o[2]) / 16f : new Vector3(0.5f);
        var ratio = definition.Ratio ?? 1f;
        var travel = definition.Travel ?? 0f;
        var offset = definition.Offset ?? 0f;
        if (!float.IsFinite(ratio) || ratio == 0f) throw Bad(source, name, $"ratio {ratio}; expected a number other than 0");
        if (motion is not (PartMotion.Turn or PartMotion.Grow) && (!float.IsFinite(travel) || travel == 0f))
            throw Bad(source, name, "no travel; a slide, a rock or a squeeze needs one");
        if (motion == PartMotion.Squeeze && travel is <= 0f or >= 1f)
            throw Bad(source, name, $"a squeeze of {travel}; expected a share between 0 and 1");
        if (!float.IsFinite(offset)) throw Bad(source, name, $"offset {offset}");
        var rest = definition.Rest ?? (motion == PartMotion.Grow ? 1f : 0f);
        if (!float.IsFinite(rest)) throw Bad(source, name, $"rest {rest}");
        return new ModelPart(name, motion, axis, origin, ratio, travel, drive, curve, offset, rest);
    }

    private static InvalidOperationException Bad(string source, string part, string what) =>
        new($"Model '{source}' part '{part}' has {what}.");
}
