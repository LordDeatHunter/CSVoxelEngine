using System;
using System.Collections.Generic;
using Voxelite.Content.Models;
using Voxelite.Entities.TowerMobs;
using Voxelite.Items;

namespace Voxelite.Player;

/// <summary>Wearable projects use the item definition's filename and the wearer's bone origins.
/// A tower outfit packs all its slots in one project per skeleton build and material.</summary>
public static class ArmorModels
{
    public static string PathOf(GearItem piece) => $"assets/models/armor/{piece.SourceName}.bbmodel";

    public static string OutfitPath(string kind, SkeletonArmor material) =>
        $"assets/models/armor/{kind}_{material.ToString().ToLowerInvariant()}.bbmodel";

    public static readonly string[] OutfitParts = ["Head", "Torso", "LegL", "LegR"];

    public static PlayerRig Load(string path, IReadOnlyList<string> parts)
    {
        var data = BbmodelLoader.Load(path, parts);
        if (data.TexturePixels == null) throw new InvalidOperationException($"Armor model '{path}' has no texture.");
        return PlayerRig.FromBbmodel(data);
    }
}
