using System;
using VoxelEngine.Items;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// One rule of <c>families.json</c>: a single match (a tag, a block sound group, a name prefix, suffix or part, or a
/// kind) and the aspects every block or item it matches carries, so a new block is never bare.
/// </summary>
internal sealed class FamilyRule
{
    private readonly Func<ushort, bool> _matches;

    private FamilyRule(Func<ushort, bool> matches, double[] value)
    {
        _matches = matches;
        Value = value;
    }

    /// <summary>The aspects as a value vector (<see cref="RecipeAspects"/>).</summary>
    internal double[] Value { get; }

    internal bool Matches(ushort id) => _matches(id);

    internal static FamilyRule Compile(ArcanaSourcesDefinition.FamilyDefinition f, string where, double[] value)
    {
        var keys = (f.Tag != null ? 1 : 0) + (f.Sfx != null ? 1 : 0) + (f.Prefix != null ? 1 : 0)
                   + (f.Suffix != null ? 1 : 0) + (f.Contains != null ? 1 : 0) + (f.Kind != null ? 1 : 0);
        if (keys != 1)
            throw new InvalidOperationException(
                $"Arcana {where} has {keys} match keys; expected exactly one of tag, sfx, prefix, suffix, contains or kind.");
        if (f.Tag is { } tag)
        {
            if (!ContentRegistry.Tags.TryGetValue(tag, out var members))
                throw new InvalidOperationException($"Arcana {where} names tag '{tag}', which is not a tag.");
            return new FamilyRule(members.Contains, value);
        }
        if (f.Sfx is { } sfx) return new FamilyRule(id => BlockType.ById[id]?.Sfx == sfx, value);
        if (f.Prefix is { } prefix) return new FamilyRule(id => NameOf(id).StartsWith(prefix, StringComparison.Ordinal), value);
        if (f.Suffix is { } suffix) return new FamilyRule(id => NameOf(id).EndsWith(suffix, StringComparison.Ordinal), value);
        if (f.Contains is { } part) return new FamilyRule(id => NameOf(id).Contains(part, StringComparison.Ordinal), value);
        return new FamilyRule(Kind(f.Kind!, where), value);
    }

    private static Func<ushort, bool> Kind(string kind, string where) => kind switch
    {
        "block" => id => BlockType.ById[id] != null,
        "item" => ItemRegistry.IsItem,
        "fluid" => id => BlockType.ById[id] is { Fluid: true },
        "light" => id => BlockType.ById[id] is { LightEmission: > 0 },
        // Kindling, the blocks a fire spell lights: what "flammable" named before wood burned too
        "flammable" => id => BlockType.ById[id] is { Burn.Kindling: true },
        "tool" => id => ItemRegistry.TryGet(id) is { IsTool: true } and not GearItem,
        "gear" => id => ItemRegistry.TryGet(id) is GearItem,
        _ => throw new InvalidOperationException(
            $"Arcana {where} has kind '{kind}'; expected block, item, fluid, light, flammable, tool or gear."),
    };

    // The bare file name of a block or item
    private static string NameOf(ushort id) =>
        BlockType.ById[id]?.Name ?? ItemRegistry.TryGet(id)?.SourceName ?? "";
}
