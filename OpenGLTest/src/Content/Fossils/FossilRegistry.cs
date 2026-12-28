using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Fossils;

/// <summary>The dinosaurs of <c>data/fossils</c> (<see cref="FossilSkeleton"/>), by the ids a save knows them by and by their
/// parts. Loaded with the content, once blocks and items are in.</summary>
public static class FossilRegistry
{
    private const int LastSaveId = 127;

    private static readonly List<FossilSkeleton> _all = [];
    private static readonly Dictionary<ushort, FossilSkeleton> _byPart = [];
    private static readonly Dictionary<int, BlockType> _pedestals = [];

    /// <summary>Every dinosaur, by name.</summary>
    public static IReadOnlyList<FossilSkeleton> All => _all;

    /// <summary>The dinosaur a save calls <paramref name="saveId"/>, or null.</summary>
    public static FossilSkeleton? OfSave(int saveId) => _all.Find(skeleton => skeleton.SaveId == saveId);

    /// <summary>The pedestal block a save calls <paramref name="saveId"/>, or null.</summary>
    public static BlockType? PedestalOf(int saveId) => _pedestals.GetValueOrDefault(saveId);

    /// <summary>The dinosaur the item <paramref name="itemId"/> is a part of, or null.</summary>
    public static FossilSkeleton? OfPart(ushort itemId) => _byPart.GetValueOrDefault(itemId);

    internal static void Reset()
    {
        _all.Clear();
        _byPart.Clear();
        _pedestals.Clear();
    }

    internal static void Load(string assetsRoot)
    {
        Reset();
        foreach (var type in BlockType.Types.Values)
            if (type.Pedestal is { } pedestal && !_pedestals.TryAdd(pedestal.SaveId, type))
                throw new InvalidOperationException($"Block '{type.Name}' has the pedestal.saveId {pedestal.SaveId} of {_pedestals[pedestal.SaveId].Name}.");
        foreach (var (name, path) in ContentFiles.JsonFilesIn(Path.Combine(assetsRoot, "data", "fossils")))
        {
            var skeleton = Parse(ContentFiles.ReadJson<FossilDefinition>(path), assetsRoot, path);
            if (OfSave(skeleton.SaveId) is { } other)
                throw new InvalidOperationException($"Fossil '{path}' has the saveId {skeleton.SaveId} of {other.Name}.");
            _all.Add(skeleton);
            foreach (var part in skeleton.Parts)
                if (!_byPart.TryAdd(part, skeleton))
                    throw new InvalidOperationException($"Fossil '{path}' lists a part twice, or one of another dinosaur's.");
        }
    }

    private static FossilSkeleton Parse(FossilDefinition definition, string assetsRoot, string path)
    {
        if (definition is not { Name: { } name, Pedestal: { } pedestal, Model: { } model, At: { Length: 3 } at, Parts: { Length: > 0 } parts })
            throw new InvalidOperationException($"Fossil '{path}' needs name, pedestal, model, at and parts.");
        if (definition.SaveId is 0 or > LastSaveId)
            throw new InvalidOperationException($"Fossil '{path}' has saveId {definition.SaveId}; it must be 1..{LastSaveId}.");
        if (parts.Length > FossilSkeleton.MaxParts)
            throw new InvalidOperationException($"Fossil '{path}' has {parts.Length} parts; at most {FossilSkeleton.MaxParts} fit.");
        if (!ContentFiles.TryResolve(pedestal, out var pedestalId) || BlockType.ById[pedestalId]?.Pedestal == null)
            throw new InvalidOperationException($"Fossil '{path}' stands on '{pedestal}', which is no pedestal.");

        var rig = PlayerRig.FromBbmodel(BbmodelLoader.Load(Path.Combine(assetsRoot, "models", "entity", model + ".bbmodel"), []));
        var ids = parts.Select(part => ContentFiles.ResolveStackable(part)
            ?? throw new InvalidOperationException($"Fossil '{path}' names '{part}', which is no item that stacks.")).ToArray();
        foreach (var part in parts)
            if (!rig.Parts.ContainsKey(BoneOf(part)))
                throw new InvalidOperationException($"Fossil '{path}' has the part '{part}', which its model '{model}' has no group for.");
        return new FossilSkeleton(definition.SaveId, name, pedestalId, new Vector3(at[0], at[1], at[2]), definition.Yaw, ids,
            Array.ConvertAll(parts, BoneOf), rig);
    }

    /// <summary>The model group of the part whose item is called <paramref name="item"/>.</summary>
    internal static string BoneOf(string item) => item.Replace("item/", "");
}
