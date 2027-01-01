using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using StbImageSharp;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Startup;

namespace VoxelEngine.Content.Models;

/// <summary>
/// Parsed Blockbench project: one skin texture plus named rigid parts
/// with pivot-relative geometry. Cube faces land in <see cref="Chunk.CubeFaces"/> order, so the
/// mesh builder reuses the exact winding the chunk mesher uses.
/// </summary>
public sealed class BbmodelData
{
    /// <summary>Top-first RGBA skin, or null when the file declares no texture.</summary>
    public byte[]? TexturePixels;
    public int TextureWidth;
    public int TextureHeight;
    /// <summary>Project texture size face UVs are authored against.</summary>
    public int ResolutionWidth = 64;
    public int ResolutionHeight = 64;
    public readonly Dictionary<string, BbmodelPart> Parts = new(StringComparer.Ordinal);

    /// <summary>The project's locators by name, each a point in model space (blocks): a spot the game looks up, like
    /// the <c>tip</c> a staff's magic leaves from (<see cref="HeldModel.Tip"/>). They add no geometry.</summary>
    public readonly Dictionary<string, Vector3> Locators = new(StringComparer.Ordinal);
    /// <summary>Keyframe clips from the project's <c>animations</c> array, in file order.</summary>
    public readonly List<AnimationClip> Animations = new();
}

public sealed class BbmodelPart
{
    /// <summary>Group origin in blocks, model space (author the model standing on y = 0).</summary>
    public Vector3 Pivot;
    /// <summary>Name of the enclosing group in the outliner, or null for a top-level group.</summary>
    public string? Parent;
    /// <summary>The group's Blockbench uuid ("" when the file has none); animators key it.</summary>
    public string Uuid = "";
    /// <summary>Composed transform around this group’s original pivot and its ancestors.</summary>
    internal Matrix4x4 Rest = Matrix4x4.Identity;
    public readonly List<BbmodelCube> Cubes = new();
}

/// <summary>One rigid element. A rotated box or free mesh carries explicit polygons alongside its bounds.</summary>
public sealed class BbmodelCube
{
    /// <summary>Bounds in blocks, relative to the owning part's pivot.</summary>
    public Vector3 Min, Max;
    internal BbmodelGeometry.Face[]? Polygons;
    /// <summary>Axis-aligned fast path in <see cref="Chunk.CubeFaces"/> order.</summary>
    public UvRect?[] Faces = new UvRect?[6];
}

/// <summary>
/// Minimal Blockbench (.bbmodel) reader for rigid models: cubes and triangle/quad meshes,
/// grouped by named parts. The player rig gives <see cref="RequiredParts"/> so a partially
/// authored rig fails fast; entity models pass no required parts and keep whatever groups the
/// file has. Groups keep their outliner nesting (<see cref="BbmodelPart.Parent"/>), and the
/// project's keyframe <c>animations</c> are parsed into <see cref="AnimationClip"/>s.
/// Rest transforms are baked into geometry and joint pivots.
/// </summary>
public static class BbmodelLoader
{
    /// <summary>Group names required for a player rig.</summary>
    public static readonly string[] RequiredParts =
        ["Torso", "Head", "UpperArmL", "UpperArmR", "ForearmL", "ForearmR",
         "ThighL", "ThighR", "ShinL", "ShinR"];

    // Blockbench face keys in Chunk.CubeFaces order: -Z, +Z, -X, +X, +Y, -Y.
    private static readonly string[] FaceKeys = ["north", "south", "west", "east", "up", "down"];
    internal const float UnitsPerBlock = 16f;

    internal static readonly FilesAhead<BbmodelData> Ahead = new(path => Parse(File.ReadAllText(path), path, File.ReadAllBytes, []));

    /// <summary>Loads a player rig model: every <see cref="RequiredParts"/> group must be non-empty.</summary>
    public static BbmodelData Load(string path) => Load(path, RequiredParts);

    /// <summary>
    /// Loads a model, requiring <paramref name="requiredParts"/> groups (each non-empty). Pass an
    /// empty list for an entity model that keeps whatever groups it authored.
    /// </summary>
    public static BbmodelData Load(string path, IReadOnlyList<string> requiredParts)
    {
        var data = Ahead.Take(path);
        RequireParts(data, path, requiredParts);
        return data;
    }

    /// <summary>
    /// Parses bbmodel JSON against the player's <see cref="RequiredParts"/>.
    /// </summary>
    public static BbmodelData Parse(string json, string path, Func<string, byte[]> readBytes) =>
        Parse(json, path, readBytes, RequiredParts);

    /// <summary>
    /// Parses bbmodel JSON. <paramref name="readBytes"/> resolves a relative texture source
    /// against the model's location (a stub in tests). <paramref name="requiredParts"/> is the set
    /// of groups that must each hold at least one element; empty means no such requirement.
    /// </summary>
    public static BbmodelData Parse(string json, string path, Func<string, byte[]> readBytes,
        IReadOnlyList<string> requiredParts)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"Model '{path}' is not valid JSON: {e.Message}", e);
        }

        using (doc)
        {
            var root = doc.RootElement;
            var data = new BbmodelData();

            if (root.TryGetProperty("resolution", out var resolution)
                && resolution.ValueKind == JsonValueKind.Object)
            {
                if (resolution.TryGetProperty("width", out var w)) data.ResolutionWidth = (int)Num(w, path, "resolution");
                if (resolution.TryGetProperty("height", out var h)) data.ResolutionHeight = (int)Num(h, path, "resolution");
            }
            if (data.ResolutionWidth <= 0 || data.ResolutionHeight <= 0)
                throw new InvalidOperationException($"Model '{path}' needs a positive 'resolution'.");

            var elements = Req(root, "elements", path, "the model");
            if (elements.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException($"Model '{path}' needs an elements array.");
            var index = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var element in elements.EnumerateArray())
                if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("uuid", out var id))
                    index[id.GetString() ?? ""] = element;
            ReadOutliner(Req(root, "outliner", path, "the model"), path, data, index, IndexGroups(root), null);

            RequireParts(data, path, requiredParts);
            ReadAnimations(root, path, data, StoresPreviewSigns(root));
            ReadTexture(root, path, readBytes, data);
            return data;
        }
    }

    private static void RequireParts(BbmodelData data, string path, IReadOnlyList<string> requiredParts)
    {
        var missing = new List<string>();
        foreach (var name in requiredParts)
            if (!data.Parts.TryGetValue(name, out var part) || part.Cubes.Count == 0)
                missing.Add(name);
        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"Model '{path}' needs one non-empty group per part; missing: {string.Join(", ", missing)}.");
    }

    // Blockbench 5 keeps a group's name, origin and rotation in the root 'groups' array and leaves only
    // its uuid and children in the outliner; this indexes that array by uuid (empty for an older file).
    private static Dictionary<string, JsonElement> IndexGroups(JsonElement root)
    {
        var groups = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!root.TryGetProperty("groups", out var list) || list.ValueKind != JsonValueKind.Array)
            return groups;

        foreach (var group in list.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object) continue;
            if (group.TryGetProperty("uuid", out var uuid) && uuid.ValueKind == JsonValueKind.String)
                groups[uuid.GetString() ?? ""] = group;
        }
        return groups;
    }

    // The element holding an outliner node's group data: the node itself when it carries its origin (a
    // file from before Blockbench 5), otherwise the root 'groups' entry with the node's uuid.
    private static JsonElement GroupData(JsonElement node, Dictionary<string, JsonElement> groups)
    {
        if (node.TryGetProperty("origin", out _)) return node;
        return node.TryGetProperty("uuid", out var uuid) && uuid.ValueKind == JsonValueKind.String
               && groups.TryGetValue(uuid.GetString() ?? "", out var group)
            ? group
            : node;
    }

    private static void ReadOutliner(JsonElement outliner, string path, BbmodelData data,
        Dictionary<string, JsonElement> elements,
        Dictionary<string, JsonElement> groups, string? group)
    {
        if (outliner.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"Model '{path}' has no 'outliner' array.");

        foreach (var entry in outliner.EnumerateArray())
        {
            // A bare string references a top-level element; only groups carry pivots, so those
            // need a named group around them.
            if (entry.ValueKind == JsonValueKind.String)
            {
                if (group == null)
                    throw new InvalidOperationException(
                        $"Model '{path}' has an element outside any group: put every element in a part group.");
                if (!elements.TryGetValue(entry.GetString() ?? "", out var element))
                    throw new InvalidOperationException($"Model '{path}' references missing element '{entry}'.");
                var owner = data.Parts[group];
                if (BbmodelGeometry.IsLocator(element))
                {
                    data.Locators[NameOf(element)] = BbmodelGeometry.LocatorPoint(element, path, owner.Rest);
                    continue;
                }
                owner.Cubes.Add(BbmodelGeometry.Read(element, path, data, owner.Rest, owner.Pivot));
                continue;
            }

            if (entry.ValueKind != JsonValueKind.Object) continue;
            var info = GroupData(entry, groups);
            var name = NameOf(info);
            var pivot = ReadVec3(Req(info, "origin", path, $"group '{name}'"), path, $"group '{name}'") / UnitsPerBlock;
            var rotation = BbmodelGeometry.Rotation(info, path, ref pivot);
            var parent = group == null ? Matrix4x4.Identity : data.Parts[group].Rest;
            var rest = Matrix4x4.CreateTranslation(-pivot) * rotation * Matrix4x4.CreateTranslation(pivot) * parent;

            // A duplicate group name keeps the first entry's parent and uuid.
            if (!data.Parts.ContainsKey(name))
                data.Parts[name] = new BbmodelPart
                {
                    Pivot = Vector3.Transform(pivot, parent),
                    Rest = rest,
                    Parent = group,
                    Uuid = entry.TryGetProperty("uuid", out var uuidEl) && uuidEl.ValueKind == JsonValueKind.String
                        ? uuidEl.GetString() ?? ""
                        : "",
                };

            if (entry.TryGetProperty("children", out var children))
                ReadOutliner(children, path, data, elements, groups, name);
        }
    }

    internal static UvRect?[] ReadFaces(JsonElement cube, string path, string cubeName, int texWidth, int texHeight)
    {
        var faces = new UvRect?[6];
        if (!cube.TryGetProperty("faces", out var facesEl) || facesEl.ValueKind != JsonValueKind.Object)
            return faces;

        for (var f = 0; f < 6; f++)
        {
            if (!facesEl.TryGetProperty(FaceKeys[f], out var face) || face.ValueKind != JsonValueKind.Object)
                continue;
            if (face.TryGetProperty("enabled", out var enabled) && !enabled.GetBoolean())
                continue;
            // A face the author cleared the texture of (Blockbench writes "texture": null) is one that can never
            // be seen, such as the side of a wall that stands against another cube: it is left out of the mesh
            if (face.TryGetProperty("texture", out var faceTexture) && faceTexture.ValueKind == JsonValueKind.Null)
                continue;
            if (face.TryGetProperty("rotation", out var rotation) && Num(rotation, path, $"cube '{cubeName}'") != 0f)
                throw new InvalidOperationException(
                    $"Model '{path}' cube '{cubeName}' has a rotated face UV: set it back to 0.");
            if (!face.TryGetProperty("uv", out var uv) || uv.ValueKind != JsonValueKind.Array || uv.GetArrayLength() != 4)
                throw new InvalidOperationException(
                    $"Model '{path}' cube '{cubeName}' needs per-face 'uv' with 4 numbers: switch the cube to per-face UV.");

            var x1 = Num(uv[0], path, $"cube '{cubeName}'");
            var y1 = Num(uv[1], path, $"cube '{cubeName}'");
            var x2 = Num(uv[2], path, $"cube '{cubeName}'");
            var y2 = Num(uv[3], path, $"cube '{cubeName}'");
            // Blockbench UVs grow down from the texture's top-left, exactly like UvRect,
            // normalized here so the rig never sees texture pixels.
            faces[f] = new UvRect(new Vector2(x1 / texWidth, y1 / texHeight),
                new Vector2(x2 / texWidth, y2 / texHeight));
        }
        return faces;
    }

    // Conversion from Blockbench's animation convention to the engine's, taken from Blockbench's
    // preview code (animation.js, BoneAnimator.displayRotation / displayPosition) and its group
    // meshes' Euler order 'ZYX':
    //   rotation (x, y, z) degrees -> engine Euler degrees (-x, -y, z), applied X first, then Y,
    //     then Z (AnimationClip.RotationFromDegrees);
    //   position (x, y, z) pixels  -> engine blocks (-x, y, z) / 16, in the parent bone's space;
    //   scale                      -> unchanged.
    // Handedness: +X is the model's right (ArmR), -Z its front. A positive engine X rotation
    // raises a hanging arm forward, so Blockbench authors type a negative x for that (as in
    // Bedrock's own humanoid animations). This is the one place the sign lives: if a clip plays
    // mirrored, fix it here, never in the clips.
    // That is the convention of files up to format 4.x. Blockbench 5 applies a Generic model's keyframes
    // as stored and, opening an older file, negates its rotation x and y and its position x; the file it
    // then saves (meta.format_version 5.0) holds those values, which are the engine's own (see
    // StoresPreviewSigns), so they are read without the flip.
    private static void ReadAnimations(JsonElement root, string path, BbmodelData data, bool previewSigns)
    {
        if (!root.TryGetProperty("animations", out var animations) || animations.ValueKind != JsonValueKind.Array)
            return;

        var uuidToName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (partName, part) in data.Parts)
            if (part.Uuid.Length > 0)
                uuidToName.TryAdd(part.Uuid, partName);

        foreach (var anim in animations.EnumerateArray())
        {
            if (anim.ValueKind != JsonValueKind.Object) continue;
            if (!anim.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(nameEl.GetString()))
                throw new InvalidOperationException($"Model '{path}' has an animation without a 'name'.");
            var name = nameEl.GetString()!;

            var loop = AnimationClip.LoopMode.Once;
            if (anim.TryGetProperty("loop", out var loopEl))
            {
                loop = (loopEl.ValueKind == JsonValueKind.String ? loopEl.GetString() : null) switch
                {
                    "loop" => AnimationClip.LoopMode.Loop,
                    "hold" => AnimationClip.LoopMode.Hold,
                    "once" => AnimationClip.LoopMode.Once,
                    var other => throw new InvalidOperationException(
                        $"Model '{path}' animation '{name}' has unknown loop mode '{other ?? loopEl.ToString()}'."),
                };
            }

            var length = 0f;
            if (anim.TryGetProperty("length", out var lengthEl))
                length = Num(lengthEl, path, $"animation '{name}' length");

            var tracks = new Dictionary<string, AnimationClip.BoneTrack>(StringComparer.Ordinal);
            var events = new List<AnimationClip.Event>();
            if (anim.TryGetProperty("animators", out var animators) && animators.ValueKind == JsonValueKind.Object)
            {
                foreach (var animator in animators.EnumerateObject())
                {
                    var value = animator.Value;
                    if (value.ValueKind != JsonValueKind.Object) continue;
                    var type = value.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String
                        ? typeEl.GetString()
                        : null;
                    if (animator.Name == "effects" || type == "effect")
                    {
                        ReadEffects(value, path, name, events);
                        continue;
                    }

                    // Blockbench keys a bone animator by the group's uuid; fall back to the
                    // animator's own name for hand-written files.
                    string? bone = null;
                    if (uuidToName.TryGetValue(animator.Name, out var byUuid))
                        bone = byUuid;
                    else if (value.TryGetProperty("name", out var boneNameEl)
                             && boneNameEl.ValueKind == JsonValueKind.String
                             && boneNameEl.GetString() is { } boneName
                             && data.Parts.ContainsKey(boneName))
                        bone = boneName;
                    if (bone == null)
                        throw new InvalidOperationException(
                            $"Model '{path}' animation '{name}' animates group '{animator.Name}' which the outliner does not have.");

                    tracks[bone] = ReadBoneTrack(value, path, name, bone, previewSigns);
                }
            }

            data.Animations.Add(new AnimationClip(name, length, loop, tracks, events));
        }
    }

    private static void ReadEffects(JsonElement animator, string path, string anim, List<AnimationClip.Event> events)
    {
        if (!animator.TryGetProperty("keyframes", out var keyframes) || keyframes.ValueKind != JsonValueKind.Array)
            return;
        foreach (var key in keyframes.EnumerateArray())
        {
            if (key.ValueKind != JsonValueKind.Object) continue;
            // Only timeline keys carry script markers; sound and particle keys are ignored.
            if (!key.TryGetProperty("channel", out var channel) || channel.ValueKind != JsonValueKind.String
                || channel.GetString() != "timeline")
                continue;
            if (!key.TryGetProperty("data_points", out var points) || points.ValueKind != JsonValueKind.Array
                || points.GetArrayLength() == 0)
                continue;
            var point = points[0];
            if (point.ValueKind != JsonValueKind.Object || !point.TryGetProperty("script", out var scriptEl)
                || scriptEl.ValueKind != JsonValueKind.String)
                continue;
            var script = scriptEl.GetString()!.Trim();
            if (script.Length == 0) continue;
            var time = Num(Req(key, "time", path, $"animation '{anim}' timeline keyframe"), path,
                $"animation '{anim}' timeline keyframe time");
            events.Add(new AnimationClip.Event(time, script));
        }
    }

    // True for a file saved by Blockbench 5 or later (meta.format_version 5.0 and up), whose keyframes are
    // already in the signs the preview applies; a file without the field is read as an older one.
    private static bool StoresPreviewSigns(JsonElement root)
    {
        if (!root.TryGetProperty("meta", out var meta) || meta.ValueKind != JsonValueKind.Object) return false;
        if (!meta.TryGetProperty("format_version", out var version) || version.ValueKind != JsonValueKind.String)
            return false;

        var major = (version.GetString() ?? "").Split('.')[0];
        return int.TryParse(major, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 5;
    }

    private static AnimationClip.BoneTrack ReadBoneTrack(JsonElement animator, string path, string anim, string bone,
        bool previewSigns)
    {
        var rotation = new List<AnimationClip.Keyframe>();
        var position = new List<AnimationClip.Keyframe>();
        var scale = new List<AnimationClip.Keyframe>();

        if (animator.TryGetProperty("keyframes", out var keyframes) && keyframes.ValueKind == JsonValueKind.Array)
        {
            foreach (var key in keyframes.EnumerateArray())
            {
                if (key.ValueKind != JsonValueKind.Object) continue;
                var channel = key.TryGetProperty("channel", out var channelEl) && channelEl.ValueKind == JsonValueKind.String
                    ? channelEl.GetString()
                    : null;
                var target = channel switch
                {
                    "rotation" => rotation,
                    "position" => position,
                    "scale" => scale,
                    _ => throw new InvalidOperationException(
                        $"Model '{path}' animation '{anim}' bone '{bone}' has unknown channel '{channel ?? "(none)"}'."),
                };

                var mode = AnimationClip.Interpolation.Linear;
                if (key.TryGetProperty("interpolation", out var interpEl))
                {
                    mode = (interpEl.ValueKind == JsonValueKind.String ? interpEl.GetString() : null) switch
                    {
                        "linear" => AnimationClip.Interpolation.Linear,
                        "catmullrom" => AnimationClip.Interpolation.CatmullRom,
                        "step" => AnimationClip.Interpolation.Step,
                        var other => throw new InvalidOperationException(
                            $"Model '{path}' animation '{anim}' bone '{bone}' has unsupported interpolation '{other ?? interpEl.ToString()}'."),
                    };
                }

                var time = Num(Req(key, "time", path, $"animation '{anim}' bone '{bone}' keyframe"), path,
                    $"animation '{anim}' bone '{bone}' keyframe time");
                if (!key.TryGetProperty("data_points", out var points) || points.ValueKind != JsonValueKind.Array
                    || points.GetArrayLength() == 0 || points[0].ValueKind != JsonValueKind.Object)
                    throw new InvalidOperationException(
                        $"Model '{path}' animation '{anim}' bone '{bone}' has a keyframe without 'data_points'.");
                // Only the first data point is used (a second one is Blockbench's split key).
                var point = points[0];
                var raw = new Vector3(AnimNum(point, "x", path, anim, bone), AnimNum(point, "y", path, anim, bone),
                    AnimNum(point, "z", path, anim, bone));

                var flip = previewSigns ? 1f : -1f;
                var value = channel switch
                {
                    "rotation" => new Vector3(flip * raw.X, flip * raw.Y, raw.Z),
                    "position" => new Vector3(flip * raw.X, raw.Y, raw.Z) / UnitsPerBlock,
                    _ => raw,
                };
                target.Add(new AnimationClip.Keyframe(time, value, mode));
            }
        }

        // OrderBy is stable, so keys at equal times keep their authored order.
        return new AnimationClip.BoneTrack
        {
            Rotation = rotation.OrderBy(k => k.Time).ToArray(),
            Position = position.OrderBy(k => k.Time).ToArray(),
            Scale = scale.OrderBy(k => k.Time).ToArray(),
        };
    }

    // A keyframe component: a JSON number, or the numeric string Blockbench writes. Molang
    // expressions (any other string) are rejected rather than silently read as 0.
    private static float AnimNum(JsonElement point, string axis, string path, string anim, string bone)
    {
        if (!point.TryGetProperty(axis, out var el))
            throw new InvalidOperationException(
                $"Model '{path}' animation '{anim}' bone '{bone}' has a keyframe without '{axis}'.");
        if (el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out var number) && float.IsFinite(number)) return number;
        var s = el.ValueKind == JsonValueKind.String ? el.GetString() ?? "" : el.ToString();
        if (el.ValueKind == JsonValueKind.String
            && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            return v;
        throw new InvalidOperationException(
            $"Model '{path}' animation '{anim}' bone '{bone}' has a non-numeric value '{s}': Molang expressions are not supported.");
    }

    private static void ReadTexture(JsonElement root, string path, Func<string, byte[]> readBytes, BbmodelData data)
    {
        if (!root.TryGetProperty("textures", out var textures) || textures.ValueKind != JsonValueKind.Array)
            return;

        string? source = null;
        foreach (var tex in textures.EnumerateArray())
        {
            if (tex.ValueKind != JsonValueKind.Object) continue;
            if (tex.TryGetProperty("source", out var sourceEl) && sourceEl.GetString() is { Length: > 0 } s)
            {
                source = s;
                break;
            }
        }
        if (source == null) return;

        byte[] bytes;
        if (source.StartsWith("data:", StringComparison.Ordinal))
        {
            var comma = source.IndexOf(',');
            try
            {
                bytes = Convert.FromBase64String(comma < 0 ? source : source[(comma + 1)..]);
            }
            catch (FormatException e)
            {
                throw new InvalidOperationException($"Model '{path}' has a corrupt embedded texture.", e);
            }
        }
        else
        {
            var baseDir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
            var resolved = Path.GetFullPath(Path.Combine(baseDir, source));
            try
            {
                bytes = readBytes(resolved);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException(
                    $"Model '{path}' references texture '{source}' which could not be read: {e.Message}", e);
            }
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            data.TexturePixels = image.Data;
            data.TextureWidth = image.Width;
            data.TextureHeight = image.Height;
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Model '{path}' texture could not be decoded as PNG.", e);
        }
    }

    internal static string NameOf(JsonElement el) =>
        el.TryGetProperty("name", out var name) ? name.GetString() ?? "?" : "?";

    internal static JsonElement Req(JsonElement obj, string name, string path, string context)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value))
            return value;
        throw new InvalidOperationException($"Model '{path}' {context} is missing '{name}'.");
    }

    internal static Vector3 ReadVec3(JsonElement array, string path, string context)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != 3)
            throw new InvalidOperationException($"Model '{path}' {context} needs 3 numbers.");
        return new Vector3(Num(array[0], path, context), Num(array[1], path, context), Num(array[2], path, context));
    }

    internal static float Num(JsonElement el, string path, string context)
    {
        if (el.ValueKind == JsonValueKind.Number) return (float)el.GetDouble();
        throw new InvalidOperationException($"Model '{path}' {context} needs a number.");
    }
}
