using System.Collections.Generic;
using System.IO;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The wire and save forms of gas the arcana works share: an aspect is its catalog index on the wire (both sides load the
/// same catalog) and its key in a save; a gas is an aspect and a tier; a column its layers, bottom first. Reads refuse
/// an index past the catalog, a tier outside 1..2 and a negative amount (<see cref="InvalidDataException"/>).
/// </summary>
internal static class GasCodec
{
    /// <summary>The most layers a column's snapshot may carry.</summary>
    private const int MaxLayers = 255;

    /// <summary>Writes an aspect or none (255).</summary>
    internal static void WriteAspect(PacketWriter writer, ArcanaAspect? aspect) =>
        writer.Write((byte)(aspect?.Index ?? byte.MaxValue));

    /// <summary>Reads what <see cref="WriteAspect"/> wrote.</summary>
    internal static ArcanaAspect? ReadAspect(PacketReader reader)
    {
        var index = reader.ReadByte();
        if (index == byte.MaxValue) return null;
        var all = ArcanaRegistry.Catalog.All;
        if (index >= all.Count) throw new InvalidDataException($"gas aspect {index} past the catalog");
        return all[index];
    }

    /// <summary>Reads a tier byte, refusing anything but 1 or 2.</summary>
    internal static int ReadTier(PacketReader reader)
    {
        var tier = reader.ReadByte();
        if (tier is < 1 or > 2) throw new InvalidDataException($"gas tier {tier}");
        return tier;
    }

    /// <summary>Writes a column's layers.</summary>
    internal static void WriteColumn(PacketWriter writer, GasColumn column)
    {
        var layers = column.Layers;
        var count = System.Math.Min(layers.Count, MaxLayers);
        writer.Write((byte)count);
        for (var i = 0; i < count; i++)
        {
            WriteAspect(writer, layers[i].Gas.Aspect);
            writer.Write((byte)layers[i].Gas.Tier);
            writer.Write(layers[i].Amount);
        }
    }

    /// <summary>Reads what <see cref="WriteColumn"/> wrote into <paramref name="column"/>.</summary>
    internal static void ReadColumn(PacketReader reader, GasColumn column)
    {
        var count = reader.ReadByte();
        var layers = new List<GasLayer>(count);
        for (var i = 0; i < count; i++)
        {
            var aspect = ReadAspect(reader) ?? throw new InvalidDataException("gas layer with no aspect");
            var tier = ReadTier(reader);
            var amount = reader.ReadInt();
            if (amount < 0) throw new InvalidDataException("gas layer with a negative amount");
            layers.Add(new GasLayer(new ArcanaOrb(aspect, tier), amount));
        }
        column.Load(layers);
    }

    /// <summary>A column's layers in save form, or null when it is empty.</summary>
    internal static List<ArcanaWorksSaveData.GasLayerData>? Export(GasColumn column)
    {
        if (column.Layers.Count == 0) return null;
        var list = new List<ArcanaWorksSaveData.GasLayerData>(column.Layers.Count);
        foreach (var layer in column.Layers)
            list.Add(new ArcanaWorksSaveData.GasLayerData { Aspect = layer.Gas.Key, Amount = layer.Amount });
        return list;
    }

    /// <summary>The saved layers back into <paramref name="column"/>; returns how many were dropped (an unknown aspect
    /// or a non-positive amount).</summary>
    internal static int Import(List<ArcanaWorksSaveData.GasLayerData>? saved, GasColumn column)
    {
        if (saved == null) return 0;
        var dropped = 0;
        var layers = new List<GasLayer>(saved.Count);
        foreach (var data in saved)
        {
            if (data.Amount <= 0 || !TryGas(data.Aspect, out var gas))
            {
                dropped++;
                continue;
            }
            layers.Add(new GasLayer(gas, data.Amount));
        }
        column.Load(layers);
        return dropped;
    }

    /// <summary>A saved aspect key (<c>fire</c>, <c>fire+</c>) as a gas.</summary>
    internal static bool TryGas(string? key, out ArcanaOrb gas)
    {
        gas = default;
        if (!ArcanaKeys.TryParse(key, ArcanaRegistry.TryGet, out var aspect, out var tier)) return false;
        gas = new ArcanaOrb(aspect, tier);
        return true;
    }
}
