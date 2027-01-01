using VoxelEngine.Saves;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The key of a thing the book can study, the one a player's scanned set and the server's judgement use: a block or
/// item by its save name (<c>block/oak_log</c>, <c>item/coal</c>), a mob by <c>mob/&lt;entity&gt;</c>, a moment by
/// <c>moment/&lt;id&gt;</c>. Names, never ids, so a scanned set survives a content change like any save.
/// </summary>
public static class ArcanaThings
{
    /// <summary>Prefix of a mob's key.</summary>
    public const string MobPrefix = "mob/";

    /// <summary>Prefix of a moment's key.</summary>
    public const string MomentPrefix = "moment/";

    /// <summary>The key of a block or item, or null for air and unnamed ids.</summary>
    public static string? Of(ushort id) => SaveNames.NameOf(HotMetals.ColdOf(id));

    /// <summary>The key of an entity kind (its file name).</summary>
    public static string Mob(string entity) => MobPrefix + entity;

    /// <summary>The key of a moment (its id in <c>moments.json</c>).</summary>
    public static string Moment(string moment) => MomentPrefix + moment;
}
