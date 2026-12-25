using System.Collections.Generic;
using System.Linq;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>The vertex inputs in use, each kept once, so that equal ones share their pipelines. Main thread only.</summary>
internal sealed class VertexLayouts
{
    private readonly Dictionary<string, VertexLayout> _layouts = [];

    /// <summary>The vertex input a program reads from a vertex array. Attributes that come from the same buffer at the same
    /// stride share a binding.</summary>
    internal VertexLayout For(GlVertexArray array, GlProgram program)
    {
        if (array.Layouts.TryGetValue(program.Id, out var known)) return known;

        var bindings = new List<VertexInputBindingDescription>();
        var attributes = new List<VertexInputAttributeDescription>();
        var sources = new List<(int Attribute, ulong Base)>();
        var streams = new List<(GlBuffer? Buffer, uint Stride, uint Divisor, ulong Base)>();
        foreach (var input in program.Interface.Inputs)
        {
            ref var attribute = ref array.Attributes[input.Location];
            var missing = !attribute.Enabled || attribute.Buffer == null;
            if (attribute.Divisor > 1) throw new VulkanException("a vertex divisor over 1 needs an extension the backend does not use");
            // One without data reads GL's constant (0, 0, 0, 1), from a buffer that never advances
            var start = missing ? 0 : attribute.Offset / attribute.Stride * attribute.Stride;
            var stream = missing ? (null, 0u, 1u, 0ul) : (attribute.Buffer, attribute.Stride, attribute.Divisor, start);
            var binding = streams.IndexOf(stream);
            if (binding < 0)
            {
                binding = streams.Count;
                streams.Add(stream);
                sources.Add((missing ? -1 : input.Location, start));
                bindings.Add(new VertexInputBindingDescription((uint)binding, stream.Item2,
                    stream.Item3 == 0 ? VertexInputRate.Vertex : VertexInputRate.Instance));
            }
            attributes.Add(missing
                ? ConstantInput(input.Location, input.Type, binding)
                : new VertexInputAttributeDescription((uint)input.Location, (uint)binding, PipelineStates.VertexFormatOf(attribute),
                    (uint)(attribute.Offset - start)));
        }
        return array.Layouts[program.Id] = Intern([.. bindings], [.. attributes], [.. sources]);
    }

    /// <summary>A layout that feeds every input of a program the constant: enough to compile its shaders with.</summary>
    internal VertexLayout Constant(GlProgram program)
    {
        var inputs = program.Interface.Inputs;
        if (inputs.Length == 0) return Intern([], [], []);
        return Intern([new VertexInputBindingDescription(0, 0, VertexInputRate.Instance)],
            [.. inputs.Select(i => ConstantInput(i.Location, i.Type, 0))], [(-1, 0ul)]);
    }

    private static VertexInputAttributeDescription ConstantInput(int location, GlslType type, int binding)
    {
        var integer = type is >= GlslType.Int and <= GlslType.UVec4;
        return new VertexInputAttributeDescription((uint)location, (uint)binding,
            integer ? Format.R32G32B32A32Uint : Format.R32G32B32A32Sfloat, integer ? 16u : 0u);
    }

    /// <summary>The one layout with these contents.</summary>
    internal VertexLayout Intern(VertexInputBindingDescription[] bindings, VertexInputAttributeDescription[] attributes,
        (int Attribute, ulong Base)[] sources)
    {
        var text = string.Join('|', bindings.Select(b => $"{b.Stride},{b.InputRate}")) + "#"
            + string.Join('|', attributes.Select(a => $"{a.Location},{a.Binding},{a.Format},{a.Offset}")) + "#" + string.Join('|', sources);
        if (!_layouts.TryGetValue(text, out var layout))
            _layouts[text] = layout = new VertexLayout(_layouts.Count, bindings, attributes, sources);
        return layout;
    }
}
