using System;
using System.Collections.Generic;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// The heart effects of the self casts by form id: every <see cref="ISelfHeart"/> class in the game assembly
/// (<see cref="CastDiscovery{T}"/>). A heart with no class of its own wraps its caster in its strip and does nothing
/// more; every shipped form has one (<c>SelfCastTests</c>).
/// </summary>
internal static class SelfHearts
{
    private static readonly Dictionary<string, ISelfHeart> ById = Build();

    /// <summary>The form ids that have a heart effect.</summary>
    public static IEnumerable<string> Ids => ById.Keys;

    /// <summary>The heart effect of <paramref name="formId"/>, or null when it has none.</summary>
    public static ISelfHeart? Of(string formId) => ById.GetValueOrDefault(formId);

    private static Dictionary<string, ISelfHeart> Build()
    {
        var hearts = new Dictionary<string, ISelfHeart>(StringComparer.Ordinal);
        foreach (var heart in CastDiscovery<ISelfHeart>.Instances)
            if (!hearts.TryAdd(heart.Id, heart))
                throw new InvalidOperationException(
                    $"Two self hearts claim the form '{heart.Id}': {hearts[heart.Id].GetType().Name} and {heart.GetType().Name}.");
        return hearts;
    }
}
