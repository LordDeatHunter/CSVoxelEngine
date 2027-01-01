using System.Collections.Generic;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// One molten metal a crucible can hold. Molten material is content rather than a
/// <see cref="FluidManager"/> fluid: it never occupies a cell, it only rides on a crucible's
/// stack and on the cast a mold is filling, so it needs an id, a tile and a tint and nothing
/// else. Ids are handed out 1-based in file-name order, which leaves 0 free as "no material".
/// </summary>
public sealed class MoltenMaterial
{
    public MoltenMaterial(byte id, string name, string displayName, string textureName, Rgba color, IReadOnlyList<Rgba> ramp,
        bool hot = true, float burnSeconds = 0f)
    {
        BurnSeconds = burnSeconds;
        Ramp = ramp;
        Hot = hot;
        Id = id;
        Name = name;
        DisplayName = displayName;
        TextureName = textureName;
        Color = color;
    }

    /// <summary>1-based id, in file-name order; 0 means "no material".</summary>
    public byte Id { get; }

    /// <summary>File name, which is how melt and cast recipes name this material.</summary>
    public string Name { get; }

    /// <summary>Display name for tooltips and previews.</summary>
    public string DisplayName { get; }

    /// <summary>The metal's own name, without the "Molten " its display name opens with ("Copper"), for a bar or a
    /// card that is already about molten metal.</summary>
    public string MetalName => DisplayName.StartsWith("Molten ", System.StringComparison.Ordinal) ? DisplayName[7..] : DisplayName;

    /// <summary>Atlas tile name the molten pool is drawn with.</summary>
    public string TextureName { get; }

    /// <summary>Tint multiplied into that tile, so one lava tile serves every metal.</summary>
    public Rgba Color { get; }

    /// <summary>Its colors in a bucket, darkest first (<see cref="Items.FluidLayer"/>).</summary>
    public IReadOnlyList<Rgba> Ramp { get; }

    /// <summary>Whether it is hot (<c>hot</c>, true by default): molten metal glows and needs a heatproof vessel, and only
    /// a hot material goes into a kiln or a smeltery. A cold liquid (latex) is lit like the world, never mixes with
    /// another material in a vessel and needs no heatproof one (<see cref="VoxelEngine.Items.LiquidVessels"/>).</summary>
    public bool Hot { get; }

    /// <summary>Seconds a liter of it (a full bucket) keeps a fire going (<c>burnSeconds</c>); 0 does not burn.</summary>
    public float BurnSeconds { get; }

    /// <summary>
    /// Atlas slice of <see cref="TextureName"/>, resolved in
    /// <see cref="ContentRegistry.BakeModels"/> once the atlas exists.
    /// </summary>
    public ushort Tile { get; internal set; }
}
