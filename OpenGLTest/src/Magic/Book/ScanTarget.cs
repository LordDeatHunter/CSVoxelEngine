using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// One thing the book is pointed at, GL-free: its kind, the study key it records
/// (<see cref="ArcanaThings"/>), and what tells the server which one it is: a block's cell, a moment's index
/// (<see cref="Moments.IndexOf"/>) or an item's id in <see cref="Id"/>. A mob is named by nothing: the server finds it
/// along the holder's own ray. <see cref="Point"/> is where it is in the world (a mob's body, a cell's middle), for the
/// holder's pose and effects only.
/// </summary>
public readonly record struct ScanTarget(ScanTargetKind Kind, string Thing, int X = 0, int Y = 0, int Z = 0, ushort Id = 0,
    Vector3 Point = default)
{
    /// <summary>The block (or plant, or fluid) <paramref name="blockId"/> in a cell.</summary>
    public static ScanTarget? Block(ushort blockId, int x, int y, int z) =>
        ArcanaThings.Of(blockId) is { } thing
            ? new ScanTarget(ScanTargetKind.Block, thing, x, y, z, blockId, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f))
            : null;

    /// <summary>The kind of <paramref name="mob"/>.</summary>
    public static ScanTarget Mob(Mob mob) =>
        new(ScanTargetKind.Mob, ArcanaThings.Mob(mob.Type.Name), Point: mob.Position);

    /// <summary>The moment <paramref name="id"/>, or null when the catalog holds none.</summary>
    public static ScanTarget? Moment(string id) =>
        Moments.IndexOf(id) is var index and >= 0
            ? new ScanTarget(ScanTargetKind.Moment, ArcanaThings.Moment(id), Id: (ushort)index)
            : null;

    /// <summary>The inventory item <paramref name="itemId"/>, or null for an id without a name.</summary>
    public static ScanTarget? Item(ushort itemId) =>
        ArcanaThings.Of(itemId) is { } thing ? new ScanTarget(ScanTargetKind.Item, thing, Id: itemId) : null;

    /// <summary>The mob's entity file name, the moment's id or the block's or item's save name: the key without its prefix.</summary>
    public string Name => Kind switch
    {
        ScanTargetKind.Mob => Thing[ArcanaThings.MobPrefix.Length..],
        ScanTargetKind.Moment => Thing[ArcanaThings.MomentPrefix.Length..],
        _ => Thing,
    };
}
