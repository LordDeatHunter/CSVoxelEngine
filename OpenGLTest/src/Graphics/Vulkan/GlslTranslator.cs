using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>The value types the engine's shaders use for plain uniforms and vertex inputs.</summary>
internal enum GlslType { Float, Vec2, Vec3, Vec4, Int, IVec2, IVec3, IVec4, UInt, UVec2, UVec3, UVec4, Bool, Mat4 }

/// <summary>A plain uniform: where its elements sit in the block every stage of the program shares.</summary>
internal sealed record GlslUniform(string Name, GlslType Type, int Count, int Offset, int Stride);

/// <summary>A sampler or image uniform: its descriptor, and the texture or image unit its first element starts at.</summary>
internal sealed record GlslOpaque(string Name, string Type, int Count, int Binding, bool IsImage, int Unit);

/// <summary>A vertex shader input.</summary>
internal sealed record GlslInput(int Location, GlslType Type);

/// <summary>A program rewritten for Vulkan: one source per stage, and what the backend needs to feed it.</summary>
internal sealed record GlslProgram(string[] Sources, GlslUniform[] Uniforms, GlslOpaque[] Opaques, int[] StorageBindings,
    GlslInput[] Inputs, int BlockBytes);

/// <summary>
/// Rewrites the engine's OpenGL GLSL into the GLSL Vulkan accepts, so both renderers build from the same shader files:
/// <list type="bullet">
/// <item>plain uniforms move into one std140 block, laid out the same in every stage (<see cref="GlslProgram.Uniforms"/>);</item>
/// <item>samplers and images get a descriptor binding, and stage outputs and inputs a location matched by name;</item>
/// <item><c>gl_VertexID</c> and <c>gl_InstanceID</c> become their Vulkan counterparts;</item>
/// <item>the vertex stage maps OpenGL's -1..1 clip depth onto Vulkan's 0..1.</item>
/// </list>
/// Takes preprocessed text (no comments, conditionals or macros left). Handles the declarations this engine writes, and
/// throws on ones it does not (a uniform with an initializer, a uniform block). Pure text work, no GPU.
/// </summary>
internal static partial class GlslTranslator
{
    /// <summary>Bindings below this are the shader's own storage buffer numbers.</summary>
    internal const int FirstOpaqueBinding = 17;

    /// <summary>The binding of the block that holds the plain uniforms.</summary>
    internal const int BlockBinding = 16;

    private static readonly HashSet<string> Qualifiers =
    [
        "uniform", "in", "out", "flat", "smooth", "noperspective", "centroid", "readonly", "writeonly", "coherent", "restrict",
        "highp", "mediump", "lowp", "invariant", "precise", "const", "buffer",
    ];

    [GeneratedRegex(@"\bgl_VertexID\b")]
    private static partial Regex VertexId();

    [GeneratedRegex(@"\bgl_InstanceID\b")]
    private static partial Regex InstanceId();

    [GeneratedRegex(@"\bvoid\s+main\s*\(\s*(void)?\s*\)")]
    private static partial Regex EntryPoint();

    [GeneratedRegex(@"^layout\s*\(([^)]*)\)\s*")]
    private static partial Regex Layout();

    [GeneratedRegex(@"^(?<name>\w+)\s*(\[\s*(?<size>\w+)\s*\])?$")]
    private static partial Regex Declarator();

    private sealed record Declaration(int Start, int End, string Layout, HashSet<string> Qualifiers, string Type,
        (string Name, int Count)[] Names);

    /// <param name="stages">The preprocessed source of each stage; the vertex stage first when there is one.</param>
    /// <param name="hasVertex">Whether the first stage is a vertex shader (false for a compute program).</param>
    internal static GlslProgram Translate(IReadOnlyList<string> stages, bool hasVertex)
    {
        var uniforms = new Dictionary<string, GlslUniform>();
        var opaques = new Dictionary<string, GlslOpaque>();
        var varyings = new Dictionary<string, int>();
        var storage = new SortedSet<int>();
        var inputs = new List<GlslInput>();
        var blockBytes = 0;
        var nextLocation = 0;
        var parsed = stages.Select(Parse).ToArray();

        foreach (var declaration in parsed.SelectMany(d => d))
        {
            if (declaration.Qualifiers.Contains("buffer"))
            {
                storage.Add(LayoutNumber(declaration.Layout, "binding") ?? throw Unsupported("a storage buffer with no binding", declaration.Type));
                continue;
            }
            if (!declaration.Qualifiers.Contains("uniform")) continue;
            foreach (var (name, count) in declaration.Names)
            {
                if (IsOpaque(declaration.Type))
                {
                    if (opaques.ContainsKey(name)) continue;
                    opaques[name] = new GlslOpaque(name, declaration.Type, Math.Max(1, count), FirstOpaqueBinding + opaques.Count,
                        declaration.Type.Contains("image"), LayoutNumber(declaration.Layout, "binding") ?? 0);
                    continue;
                }
                var type = TypeOf(declaration.Type);
                if (uniforms.TryGetValue(name, out var known))
                {
                    if (known.Type != type || known.Count != count) throw Unsupported("a uniform two stages declare differently", name);
                    continue;
                }
                var (size, alignment) = Std140(type);
                // An array's elements are padded to a vec4 each
                var stride = count > 0 ? (size + 15) / 16 * 16 : size;
                if (count > 0) alignment = 16;
                var offset = (blockBytes + alignment - 1) / alignment * alignment;
                uniforms[name] = new GlslUniform(name, type, count, offset, stride);
                blockBytes = offset + stride * Math.Max(1, count);
            }
        }

        var block = Block(uniforms.Values);
        var sources = new string[stages.Count];
        for (var stage = 0; stage < stages.Count; stage++)
        {
            var isVertex = hasVertex && stage == 0;
            var text = new StringBuilder(stages[stage]);
            // Back to front, so earlier positions stay right
            foreach (var declaration in Enumerable.Reverse(parsed[stage]))
            {
                var replacement = Rewrite(declaration, opaques, varyings, ref nextLocation, isVertex, hasVertex && !isVertex, inputs);
                if (replacement == null) continue;
                text.Remove(declaration.Start, declaration.End - declaration.Start).Insert(declaration.Start, replacement);
            }
            sources[stage] = Finish(text.ToString(), block, isVertex);
        }
        return new GlslProgram(sources, [.. uniforms.Values], [.. opaques.Values], [.. storage], [.. inputs], (blockBytes + 15) / 16 * 16);
    }

    // The declaration as Vulkan wants it, or null to leave it alone
    private static string? Rewrite(Declaration declaration, Dictionary<string, GlslOpaque> opaques, Dictionary<string, int> varyings,
        ref int nextLocation, bool isVertex, bool isFragment, List<GlslInput> inputs)
    {
        if (declaration.Qualifiers.Contains("buffer")) return null;
        if (declaration.Qualifiers.Contains("uniform"))
        {
            if (!IsOpaque(declaration.Type)) return "";
            var format = string.Join(", ", declaration.Layout.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(part => !part.StartsWith("binding")));
            var access = string.Join(' ', declaration.Qualifiers.Where(q => q != "uniform"));
            return string.Concat(declaration.Names.Select(n =>
                $"layout({(format.Length > 0 ? format + ", " : "")}binding = {opaques[n.Name].Binding}) uniform {access} {declaration.Type} {n.Name}{Brackets(n.Count)};"));
        }

        var isInput = declaration.Qualifiers.Contains("in");
        if (!isInput && !declaration.Qualifiers.Contains("out")) return null;
        var location = LayoutNumber(declaration.Layout, "location");
        if (isVertex && isInput)
        {
            inputs.Add(new GlslInput(location ?? throw Unsupported("a vertex input with no location", declaration.Names[0].Name), TypeOf(declaration.Type)));
            return null;
        }
        var qualifiers = string.Join(' ', declaration.Qualifiers);
        if (isFragment && !isInput)
            return location != null ? null : $"layout(location = 0) {qualifiers} {declaration.Type} {declaration.Names[0].Name};";

        var text = new StringBuilder();
        foreach (var (name, count) in declaration.Names)
        {
            if (!varyings.TryGetValue(name, out var at))
            {
                varyings[name] = at = nextLocation;
                nextLocation += Math.Max(1, count) * (declaration.Type == "mat4" ? 4 : 1);
            }
            text.Append($"layout(location = {at}) {qualifiers} {declaration.Type} {name}{Brackets(count)};");
        }
        return text.ToString();
    }

    private static string Finish(string text, string block, bool isVertex)
    {
        if (isVertex)
        {
            text = VertexId().Replace(text, "gl_VertexIndex");
            text = InstanceId().Replace(text, "(gl_InstanceIndex - gl_BaseInstance)");
            text = EntryPoint().Replace(text, "void glMain()")
                   + "\nvoid main() { glMain(); gl_Position.z = (gl_Position.z + gl_Position.w) * 0.5; }\n";
        }
        // The block goes right after the #version line, which must stay the first
        var version = text.IndexOf("#version", StringComparison.Ordinal);
        if (version < 0) throw Unsupported("a shader with no #version", "");
        var end = text.IndexOf('\n', version);
        return text[version..(end + 1)] + block + text[(end + 1)..];
    }

    private static string Block(IReadOnlyCollection<GlslUniform> uniforms)
    {
        if (uniforms.Count == 0) return "";
        var text = new StringBuilder($"layout(std140, binding = {BlockBinding}) uniform GlUniforms {{\n");
        foreach (var uniform in uniforms.OrderBy(u => u.Offset))
            text.Append($"    layout(offset = {uniform.Offset}) {uniform.Type.ToString().ToLowerInvariant()} {uniform.Name}{Brackets(uniform.Count)};\n");
        return text.Append("};\n").ToString();
    }

    private static string Brackets(int count) => count > 0 ? $"[{count}]" : "";

    // Every declaration outside a function that has one of the qualifiers above, in order
    private static List<Declaration> Parse(string source)
    {
        var found = new List<Declaration>();
        var constants = new Dictionary<string, int>();
        int depth = 0, start = 0;
        var body = false;
        for (var i = 0; i < source.Length; i++)
        {
            switch (source[i])
            {
                case '#' when depth == 0 && string.IsNullOrWhiteSpace(source[start..i]):
                    var line = source.IndexOf('\n', i);
                    i = line < 0 ? source.Length : line;
                    start = i + 1;
                    break;
                case '{':
                    depth++;
                    body = true;
                    break;
                case '}' when --depth == 0:
                    // A function ends here; a block or struct goes on to its semicolon
                    if (source[start..source.IndexOf('{', start)].TrimEnd().EndsWith(')'))
                    {
                        start = i + 1;
                        body = false;
                    }
                    break;
                case ';' when depth == 0:
                    while (start < i && char.IsWhiteSpace(source[start])) start++;
                    if (Read(source, start, i + 1, body, constants) is { } declaration) found.Add(declaration);
                    start = i + 1;
                    body = false;
                    break;
            }
        }
        return found;
    }

    private static Declaration? Read(string source, int start, int end, bool hasBody, Dictionary<string, int> constants)
    {
        var text = source[start..(end - 1)];
        var layout = Layout().Match(text);
        var rest = layout.Success ? text[layout.Length..] : text;
        var qualifiers = new HashSet<string>();
        while (true)
        {
            var word = rest.TakeWhile(c => char.IsLetterOrDigit(c) || c == '_').Count();
            if (word == 0 || !Qualifiers.Contains(rest[..word])) break;
            qualifiers.Add(rest[..word]);
            rest = rest[word..].TrimStart();
        }
        if (qualifiers.Count == 0 || rest.Length == 0) return null;
        if (qualifiers.Contains("const"))
        {
            var constant = Regex.Match(rest, @"^int\s+(\w+)\s*=\s*(\d+)$");
            if (constant.Success) constants[constant.Groups[1].Value] = int.Parse(constant.Groups[2].Value);
            return null;
        }
        if (hasBody)
        {
            if (qualifiers.Contains("uniform")) throw Unsupported("a uniform block", rest[..rest.IndexOf('{')].Trim());
            return new Declaration(start, end, layout.Groups[1].Value, qualifiers, "", []);
        }

        var typeLength = rest.TakeWhile(c => !char.IsWhiteSpace(c)).Count();
        var type = rest[..typeLength];
        var names = rest[typeLength..].Split(',').Select(part =>
        {
            var declarator = Declarator().Match(part.Trim());
            if (!declarator.Success) throw Unsupported("the declaration", text.Trim());
            var size = declarator.Groups["size"];
            var count = !size.Success ? 0 : int.TryParse(size.Value, out var literal) ? literal
                : constants.TryGetValue(size.Value, out var constant) ? constant
                : throw Unsupported("an array size that is not a constant", text.Trim());
            return (declarator.Groups["name"].Value, count);
        }).ToArray();
        return new Declaration(start, end, layout.Groups[1].Value, qualifiers, type, names);
    }

    private static int? LayoutNumber(string layout, string key)
    {
        var match = Regex.Match(layout, $@"\b{key}\s*=\s*(\d+)");
        return match.Success ? int.Parse(match.Groups[1].Value) : null;
    }

    private static bool IsOpaque(string type) => type.Contains("sampler") || type.Contains("image");

    private static GlslType TypeOf(string type) =>
        Enum.TryParse<GlslType>(type, true, out var known) ? known : throw Unsupported("the type", type);

    private static (int Size, int Alignment) Std140(GlslType type) => type switch
    {
        GlslType.Vec2 or GlslType.IVec2 or GlslType.UVec2 => (8, 8),
        GlslType.Vec3 or GlslType.IVec3 or GlslType.UVec3 => (12, 16),
        GlslType.Vec4 or GlslType.IVec4 or GlslType.UVec4 => (16, 16),
        GlslType.Mat4 => (64, 16),
        _ => (4, 4),
    };

    private static NotSupportedException Unsupported(string what, string where) =>
        new($"The Vulkan shader translation does not handle {what}: {where}");
}
