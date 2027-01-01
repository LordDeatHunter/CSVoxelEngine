using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Reads <c>assets/data/arcana</c>: <c>traits.json</c>, <c>aspects/</c>, <c>fusions/</c> and <c>moments.json</c> into an
/// <see cref="ArcanaCatalog"/>, refusing anything inconsistent with an error that names the file: an unknown id, an
/// opposite that does not name this aspect back, a fusion of opposites or of a fused aspect, two fusions of the same
/// pair, a missing field, a bad color. <see cref="Read"/> touches no static state, so tests call it on a temp folder;
/// <see cref="Load"/> publishes the result.
/// </summary>
internal static class ArcanaLoader
{
    internal static void Load(string folder) => ArcanaRegistry.Publish(Read(folder));

    /// <summary>The catalog under <paramref name="folder"/>; an empty one when the folder is missing.</summary>
    internal static ArcanaCatalog Read(string folder)
    {
        if (!Directory.Exists(folder))
            return new ArcanaCatalog([], new Dictionary<string, ArcanaTrait>(), new Dictionary<string, ArcanaMoment>());

        var traits = ReadTraits(Path.Combine(folder, "traits.json"));
        var definitions = new Dictionary<string, (ArcanaAspectDefinition Definition, string Path)>(StringComparer.Ordinal);
        var aspects = new List<ArcanaAspect>();
        foreach (var (id, path) in ContentFiles.JsonFilesIn(Path.Combine(folder, "aspects")))
        {
            var definition = ContentFiles.ReadJson<ArcanaAspectDefinition>(path);
            definitions[id] = (definition, path);
            aspects.Add(CompileBase(id, definition, path, traits));
        }
        var byId = aspects.ToDictionary(a => a.Id, StringComparer.Ordinal);
        LinkOpposites(aspects, byId, definitions);

        var fusionsFolder = Path.Combine(folder, "fusions");
        var fused = new List<ArcanaAspect>();
        if (Directory.Exists(fusionsFolder))
        {
            var pairs = new Dictionary<(ArcanaAspect, ArcanaAspect), string>();
            foreach (var (id, path) in ContentFiles.JsonFilesIn(fusionsFolder))
            {
                if (byId.ContainsKey(id))
                    throw new InvalidOperationException($"Arcana fusion '{path}' has the id of the base aspect '{id}'.");
                var fusion = CompileFusion(id, ContentFiles.ReadJson<ArcanaAspectDefinition>(path), path, traits, byId);
                var (first, second) = fusion.Parents!.Value;
                if (pairs.TryGetValue((first, second), out var other) || pairs.TryGetValue((second, first), out other))
                    throw new InvalidOperationException(
                        $"Arcana fusion '{path}' fuses {first.Id} and {second.Id}, which '{other}' already fuses.");
                pairs[(first, second)] = path;
                fused.Add(fusion);
            }
        }

        var all = aspects.OrderBy(a => a.Group).ThenBy(a => a.Id, StringComparer.Ordinal)
            .Concat(fused.OrderBy(a => a.Id, StringComparer.Ordinal)).ToList();
        for (var i = 0; i < all.Count; i++) all[i].Index = i;
        var lookup = all.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var moments = ReadMoments(Path.Combine(folder, "moments.json"), id => lookup.GetValueOrDefault(id));
        return new ArcanaCatalog(all, traits, moments);
    }

    private static Dictionary<string, ArcanaTrait> ReadTraits(string path)
    {
        var traits = new Dictionary<string, ArcanaTrait>(StringComparer.Ordinal);
        if (!File.Exists(path)) throw new InvalidOperationException($"Arcana trait file '{path}' is missing.");
        foreach (var (id, t) in ContentFiles.ReadJson<Dictionary<string, ArcanaTraitDefinition>>(path))
        {
            if (t == null || Blank(t.Name) || Blank(t.Verb) || Blank(t.Description) || Blank(t.Self))
                throw new InvalidOperationException(
                    $"Arcana trait '{id}' in '{path}' needs a name, a verb, a description and a self text.");
            if (t.Cost is not { } cost || !float.IsFinite(cost) || cost <= 0f)
                throw new InvalidOperationException($"Arcana trait '{id}' in '{path}' has cost {t.Cost}; expected above 0.");
            traits[id] = new ArcanaTrait(id, t.Name!, t.Verb!, t.Description!, t.Self!, cost,
                Share(t.Power, id, path), Share(t.Reach, id, path), Share(t.Size, id, path), Share(t.Duration, id, path));
            if (!Blank(t.Mood)) traits[id].Mood = t.Mood!.Trim();
        }
        return traits;
    }

    private static float Share(float? value, string id, string path)
    {
        var v = value ?? 0f;
        if (!float.IsFinite(v) || v is < -1f or > 2f)
            throw new InvalidOperationException($"Arcana trait '{id}' in '{path}' has a scale {v}; expected -1..2.");
        return v;
    }

    private static ArcanaAspect CompileBase(string id, ArcanaAspectDefinition d, string path,
        IReadOnlyDictionary<string, ArcanaTrait> traits)
    {
        if (d.Parents != null)
            throw new InvalidOperationException($"Arcana aspect '{path}' lists parents; fusions belong in fusions/.");
        if (!TryGroup(d.Group, out var group))
            throw new InvalidOperationException(
                $"Arcana aspect '{path}' has group '{d.Group}'; expected everyday, force, oddity or worldly.");
        if (d.Studies is not { } studies || studies < 1)
            throw new InvalidOperationException($"Arcana aspect '{path}' has studies {d.Studies}; expected 1 or more.");
        if (d.Greater?.Studies is not { } greaterStudies || greaterStudies < 1)
            throw new InvalidOperationException(
                $"Arcana aspect '{path}' has greater.studies {d.Greater?.Studies}; expected 1 or more.");
        var aspect = Common(id, d, path, traits, group, studies, greaterStudies);
        aspect.Heart = CompileHeart(d.Heart, path, traits);
        return aspect;
    }

    private static ArcanaAspect CompileFusion(string id, ArcanaAspectDefinition d, string path,
        IReadOnlyDictionary<string, ArcanaTrait> traits, IReadOnlyDictionary<string, ArcanaAspect> bases)
    {
        if (d.Group != null || d.Opposite != null || d.Studies != null || d.Heart != null || d.Greater?.Studies != null)
            throw new InvalidOperationException(
                $"Arcana fusion '{path}' gives a group, opposite, studies or heart; a fusion takes them from its parents.");
        if (d.Parents is not { Length: 2 } parents)
            throw new InvalidOperationException($"Arcana fusion '{path}' needs exactly two parents.");
        var first = Parent(parents[0], path, bases);
        var second = Parent(parents[1], path, bases);
        if (first == second)
            throw new InvalidOperationException($"Arcana fusion '{path}' fuses {first.Id} with itself.");
        if (first.Opposite == second)
            throw new InvalidOperationException(
                $"Arcana fusion '{path}' fuses {first.Id} and {second.Id}, which are opposites: they cancel instead.");
        var aspect = Common(id, d, path, traits, AspectGroup.Fusion, 0, 0);
        aspect.Parents = (first, second);
        aspect.Heart = first.Heart;
        aspect.PaysWithHealth |= first.PaysWithHealth || second.PaysWithHealth;
        return aspect;
    }

    private static ArcanaAspect Parent(string? id, string path, IReadOnlyDictionary<string, ArcanaAspect> bases) =>
        id != null && bases.TryGetValue(id, out var aspect)
            ? aspect
            : throw new InvalidOperationException($"Arcana fusion '{path}' names parent '{id}', which is not a base aspect.");

    private static ArcanaAspect Common(string id, ArcanaAspectDefinition d, string path,
        IReadOnlyDictionary<string, ArcanaTrait> traits, AspectGroup group, int studies, int greaterStudies)
    {
        if (Blank(d.Name) || Blank(d.Adjective) || Blank(d.Description))
            throw new InvalidOperationException($"Arcana aspect '{path}' needs a name, an adjective and a description.");
        if (id.Contains(ArcanaKeys.GreaterMark) || id.Contains(',') || id.Contains(':') || id == ArcanaKeys.EmptyPlace)
            throw new InvalidOperationException($"Arcana aspect '{path}' has an id with a reserved character.");
        var pay = d.Pay ?? "mana";
        if (pay is not ("mana" or "health"))
            throw new InvalidOperationException($"Arcana aspect '{path}' has pay '{d.Pay}'; expected mana or health.");
        var ring = Traits(d.Ring, "ring", path, traits);
        if (ring.Count == 0)
            throw new InvalidOperationException($"Arcana aspect '{path}' has no ring traits; as a ring orb it would do nothing.");
        if (d.Greater is not { } greater || Blank(greater.Text))
            throw new InvalidOperationException($"Arcana aspect '{path}' needs a greater object with a text.");
        var adds = Traits(greater.Adds, "greater.adds", path, traits);
        if (adds.Count == 0)
            throw new InvalidOperationException($"Arcana aspect '{path}' has a greater version that adds nothing.");
        var (hex, color) = Color(d.Color, path);
        return new ArcanaAspect(id, d.Name!, d.Adjective!, d.Description!, hex, color, group, studies, pay == "health",
            ring, new GreaterProfile(greaterStudies, adds, greater.Text!));
    }

    private static List<TraitAmount> Traits(Dictionary<string, int>? map, string field, string path,
        IReadOnlyDictionary<string, ArcanaTrait> traits)
    {
        var list = new List<TraitAmount>();
        if (map == null) return list;
        foreach (var (id, strength) in map.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!traits.TryGetValue(id, out var trait))
                throw new InvalidOperationException($"Arcana aspect '{path}' has {field} trait '{id}', which traits.json does not define.");
            if (strength < 1)
                throw new InvalidOperationException($"Arcana aspect '{path}' has {field} trait '{id}' at {strength}; expected 1 or more.");
            list.Add(new TraitAmount(trait, strength));
        }
        return list;
    }

    private static HeartForm CompileHeart(ArcanaAspectDefinition.HeartDefinition? h, string path,
        IReadOnlyDictionary<string, ArcanaTrait> traits)
    {
        if (h == null || Blank(h.Form) || Blank(h.Noun) || Blank(h.Text) || Blank(h.Self) || h.Held == null)
            throw new InvalidOperationException(
                $"Arcana aspect '{path}' needs a heart with a form, a noun, a text, a self text and held.");
        float Positive(float? value, string field, bool zeroOk = false)
        {
            if (value is { } v && float.IsFinite(v) && (v > 0f || (zeroOk && v == 0f))) return v;
            throw new InvalidOperationException($"Arcana aspect '{path}' has heart.{field} {value}; expected a number above 0.");
        }
        foreach (var said in h.Says ?? [])
            if (!traits.ContainsKey(said))
                throw new InvalidOperationException($"Arcana aspect '{path}' has heart.says '{said}', which is no trait.");
        return new HeartForm(h.Form!, h.Noun!, h.Text!, h.Held.Value, Positive(h.Cost, "cost"), Positive(h.Power, "power"),
            Positive(h.Reach, "reach"), Positive(h.Size, "size"), Positive(h.Duration, "duration", zeroOk: true), h.Self!)
        {
            Says = h.Says ?? [],
        };
    }

    private static void LinkOpposites(List<ArcanaAspect> aspects, Dictionary<string, ArcanaAspect> byId,
        Dictionary<string, (ArcanaAspectDefinition Definition, string Path)> definitions)
    {
        // Unknown ids first, so the error names the file that holds the bad id
        foreach (var (definition, path) in definitions.Values)
            if (definition.Opposite != null && !byId.ContainsKey(definition.Opposite))
                throw new InvalidOperationException(
                    $"Arcana aspect '{path}' names opposite '{definition.Opposite}', which is not a base aspect.");
        foreach (var aspect in aspects)
        {
            var (definition, path) = definitions[aspect.Id];
            if (definition.Opposite == null)
            {
                if (definitions.Values.FirstOrDefault(o => o.Definition.Opposite == aspect.Id) is { Path: { } other })
                    throw new InvalidOperationException(
                        $"Arcana aspect '{other}' names opposite '{aspect.Id}', whose file '{path}' names none back: opposites must be mutual.");
                continue;
            }
            var opposite = byId[definition.Opposite];
            if (opposite == aspect)
                throw new InvalidOperationException($"Arcana aspect '{path}' is its own opposite.");
            if (definitions[opposite.Id].Definition.Opposite != aspect.Id)
                throw new InvalidOperationException(
                    $"Arcana aspect '{path}' names opposite '{opposite.Id}', whose file names '{definitions[opposite.Id].Definition.Opposite ?? "none"}' back: opposites must be mutual.");
            aspect.Opposite = opposite;
        }
    }

    private static Dictionary<string, ArcanaMoment> ReadMoments(string path, Func<string, ArcanaAspect?> lookup)
    {
        var moments = new Dictionary<string, ArcanaMoment>(StringComparer.Ordinal);
        if (!File.Exists(path)) return moments;
        foreach (var (id, m) in ContentFiles.ReadJson<Dictionary<string, ArcanaMomentDefinition>>(path))
        {
            if (m == null || Blank(m.Name) || Blank(m.Description))
                throw new InvalidOperationException($"Arcana moment '{id}' in '{path}' needs a name and a description.");
            var aspects = AspectAmounts(m.Aspects, $"moment '{id}' in '{path}'", lookup);
            if (aspects.Count == 0)
                throw new InvalidOperationException($"Arcana moment '{id}' in '{path}' carries no aspects.");
            moments[id] = new ArcanaMoment(id, m.Name!, m.Description!, aspects);
        }
        return moments;
    }

    /// <summary>
    /// An aspect-key-to-amount map compiled, by aspect index then tier; refuses an unknown key or an amount below 1,
    /// naming <paramref name="where"/>.
    /// </summary>
    internal static List<AspectAmount> AspectAmounts(Dictionary<string, int>? map, string where,
        Func<string, ArcanaAspect?> lookup)
    {
        var list = new List<AspectAmount>();
        if (map == null) return list;
        foreach (var (key, amount) in map)
        {
            if (!ArcanaKeys.TryParse(key, lookup, out var aspect, out var tier))
                throw new InvalidOperationException($"Arcana {where} names aspect '{key}', which is not an aspect id.");
            if (amount < 1)
                throw new InvalidOperationException($"Arcana {where} gives '{key}' amount {amount}; expected 1 or more.");
            list.Add(new AspectAmount(aspect, tier, amount));
        }
        list.Sort(AspectAmount.Order);
        return list;
    }

    private static (string Hex, Vector3 Color) Color(string? text, string path)
    {
        if (text is { Length: 7 } && text[0] == '#'
            && int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return (text.ToUpperInvariant(),
                new Vector3(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f));
        throw new InvalidOperationException($"Arcana aspect '{path}' has color '{text}'; expected #RRGGBB.");
    }

    private static bool TryGroup(string? text, out AspectGroup group)
    {
        group = text switch
        {
            "everyday" => AspectGroup.Everyday,
            "force" => AspectGroup.Force,
            "oddity" => AspectGroup.Oddity,
            "worldly" => AspectGroup.Worldly,
            _ => AspectGroup.Fusion,
        };
        return group != AspectGroup.Fusion;
    }

    /// <summary>The group a staff's <c>arcana.groups</c> names (<c>everyday</c> ... <c>worldly</c>), or null.</summary>
    internal static AspectGroup? ParseGroup(string? text) => TryGroup(text, out var group) ? group : null;

    private static bool Blank(string? text) => string.IsNullOrWhiteSpace(text);
}
