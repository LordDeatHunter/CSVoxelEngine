using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Builds the <see cref="ArcanaSourceTable"/> from <c>assets/data/arcana/sources/*.json</c> (things listed by name),
/// the recipes (<see cref="RecipeAspects"/>) and <c>families.json</c> (rules by tag, sound group, name or kind), after
/// every block, item, recipe, tag and entity has loaded. A block or item takes its listed aspects; else what its recipes
/// derive; else the first family rule it matches; a multiblock part with none takes its anchor's. A family value also
/// seeds the derivation for a thing no recipe makes. Every error names its file: an unknown thing or aspect, a thing
/// listed twice, a family rule with no or several match keys.
/// </summary>
internal static class ArcanaSourceLoader
{
    internal static void Load(string folder, ArcanaCatalog catalog) => ArcanaSources.Publish(Read(folder, catalog));

    internal static ArcanaSourceTable Read(string folder, ArcanaCatalog catalog)
    {
        var width = catalog.All.Count * 2;
        var idCount = BlockType.ById.Length;
        var listed = new Dictionary<int, double[]>();
        var mobs = new Dictionary<string, AspectAmount[]>(StringComparer.Ordinal);
        ReadListed(Path.Combine(folder, "sources"), catalog, width, listed, mobs);
        var rules = ReadFamilies(Path.Combine(folder, "families.json"), catalog, width);

        var family = new double[]?[idCount];
        foreach (var id in Things())
            family[id] = rules.FirstOrDefault(r => r.Matches(id))?.Value;

        var makings = RecipeMakings.All();
        var made = new HashSet<int>(makings.SelectMany(m => m.Outputs.Select(o => o.Node)));
        var seeds = new Dictionary<int, double[]>(listed);
        for (var id = 0; id < idCount; id++)
            if (family[id] is { } value && !made.Contains(id) && !seeds.ContainsKey(id)) seeds[id] = value;
        var derived = RecipeAspects.Derive(seeds, makings, width, Settle);

        var byId = new AspectAmount[]?[idCount];
        var origins = new SourceOrigin[idCount];
        for (var id = 1; id < idCount; id++)
        {
            if (listed.TryGetValue(id, out var own))
                Set(id, own, SourceOrigin.Listed);
            else if (made.Contains(id) && derived.TryGetValue(id, out var fromRecipe) && Set(id, fromRecipe, SourceOrigin.Recipe))
                continue;
            else if (family[id] is { } fromFamily)
                Set(id, fromFamily, SourceOrigin.Family);
        }
        // A multiblock's other cells answer like its anchor, and every cell of a big wheel, dry or flooded, like its hub
        foreach (var type in BlockType.Types.Values)
        {
            var whole = WheelShape.IsWheelCell(type.Id) ? WheelShape.HubBlockOf(type.Id) : type.MultiblockAnchorId;
            if (whole == 0 || byId[type.Id] != null) continue;
            byId[type.Id] = byId[whole];
            origins[type.Id] = origins[whole];
        }

        var moments = catalog.Moments.ToDictionary(m => m.Key, m => m.Value.Aspects.ToArray(), StringComparer.Ordinal);
        return new ArcanaSourceTable(byId, origins, mobs, moments);

        bool Set(int id, double[] value, SourceOrigin origin)
        {
            var amounts = Amounts(value, catalog);
            if (amounts.Length == 0) return false;
            byId[id] = amounts;
            origins[id] = origin;
            return true;
        }
    }

    /// <summary>Every block and item id with content behind it; a hot metal piece carries what its cold form does.</summary>
    internal static IEnumerable<ushort> Things() =>
        BlockType.Types.Keys.Concat(ItemRegistry.All.Where(i => i is not BlockItem && !HotMetals.IsHot(i.Id)).Select(i => i.Id)).Distinct();

    private static void ReadListed(string folder, ArcanaCatalog catalog, int width, Dictionary<int, double[]> listed,
        Dictionary<string, AspectAmount[]> mobs)
    {
        if (!Directory.Exists(folder)) return;
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, path) in ContentFiles.JsonFilesIn(folder))
        {
            var file = ContentFiles.ReadJson<ArcanaSourcesDefinition>(path);
            if (file.Families != null)
                throw new InvalidOperationException($"Arcana source file '{path}' lists families; they belong in families.json.");
            foreach (var (name, map) in file.Things ?? [])
            {
                if (seen.TryGetValue(name, out var other))
                    throw new InvalidOperationException($"Arcana source file '{path}' lists '{name}', which '{other}' already lists.");
                seen[name] = path;
                var amounts = ArcanaLoader.AspectAmounts(map, $"source file '{path}' for '{name}'", catalog.TryGet);
                if (amounts.Count == 0)
                    throw new InvalidOperationException($"Arcana source file '{path}' gives '{name}' no aspects.");
                if (name.StartsWith(ArcanaThings.MobPrefix, StringComparison.Ordinal))
                {
                    var entity = name[ArcanaThings.MobPrefix.Length..];
                    if (EntityRegistry.TryGet(entity) == null)
                        throw new InvalidOperationException($"Arcana source file '{path}' lists '{name}', which is not an entity.");
                    mobs[entity] = [.. amounts];
                    continue;
                }
                if (!ContentFiles.TryResolve(name, out var id) || id == BlockType.Air)
                    throw new InvalidOperationException($"Arcana source file '{path}' lists '{name}', which is not a block or item.");
                listed[id] = Vector(amounts, width);
            }
        }
    }

    private static List<FamilyRule> ReadFamilies(string path, ArcanaCatalog catalog, int width)
    {
        var rules = new List<FamilyRule>();
        if (!File.Exists(path)) return rules;
        var file = ContentFiles.ReadJson<ArcanaSourcesDefinition>(path);
        if (file.Things != null)
            throw new InvalidOperationException($"Arcana family file '{path}' lists things; they belong in sources/.");
        var index = 0;
        foreach (var f in file.Families ?? [])
        {
            var where = $"family #{index++} in '{path}'";
            var amounts = ArcanaLoader.AspectAmounts(f.Aspects, where, catalog.TryGet);
            if (amounts.Count == 0) throw new InvalidOperationException($"Arcana {where} gives no aspects.");
            rules.Add(FamilyRule.Compile(f, where, Vector(amounts, width)));
        }
        return rules;
    }

    private static double[] Vector(IEnumerable<AspectAmount> amounts, int width)
    {
        var value = new double[width];
        foreach (var a in amounts) value[a.Aspect.Index * 2 + a.Tier - 1] += a.Amount;
        return value;
    }

    // An offer as the whole amounts a thing shows: floored, only the strongest MaxAspectsPerThing kept
    private static double[] Settle(double[] value)
    {
        var settled = new double[value.Length];
        for (var k = 0; k < value.Length; k++)
            // A hair over the floor keeps 2.9999999 from a chain of 0.8s at 2
            settled[k] = Math.Floor(value[k] + 1e-9);
        var kept = Enumerable.Range(0, value.Length).Where(k => settled[k] > 0)
            .OrderByDescending(k => settled[k]).ThenBy(k => k).Take(ArcanaConfig.MaxAspectsPerThing).ToHashSet();
        for (var k = 0; k < value.Length; k++)
            if (!kept.Contains(k)) settled[k] = 0;
        return settled;
    }

    // A value vector as amounts: floored, zeros dropped, the strongest MaxAspectsPerThing kept, in Order
    private static AspectAmount[] Amounts(double[] value, ArcanaCatalog catalog)
    {
        var list = new List<AspectAmount>();
        for (var k = 0; k < value.Length; k++)
        {
            // A hair over the floor keeps 2.9999999 from a chain of 0.8s at 2
            var amount = (int)Math.Floor(value[k] + 1e-9);
            if (amount > 0) list.Add(new AspectAmount(catalog.All[k / 2], k % 2 + 1, amount));
        }
        if (list.Count > ArcanaConfig.MaxAspectsPerThing)
            list = list.OrderByDescending(a => a.Amount).ThenBy(a => a.Aspect.Index).ThenBy(a => a.Tier)
                .Take(ArcanaConfig.MaxAspectsPerThing).ToList();
        list.Sort(AspectAmount.Order);
        return [.. list];
    }
}
