using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Chambers.Forms;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// Rolls one chamber from its candidate (salt <see cref="LayoutSalt"/>): the main dome's aspect, heading, lean, floor
/// tilt and scree, up to <see cref="ChamberConfig.MaxSatellites"/> satellite domes on its rim with floors above or below
/// its own, and its themes: one, two from <see cref="ChamberConfig.SecondThemeRadius"/>, three from
/// <see cref="ChamberConfig.ThirdThemeRadius"/>, drawn without repeats from weights the cave biome under it favors
/// (<see cref="CaveBiomes.SubBandAt"/>: crystal spires, fungal table rocks and terraces, the magma deep arches, broken
/// pillars and bridges). A room from <see cref="ChamberConfig.AlwaysPillarRadius"/> always holds pillars, and every room
/// gets scree heaps at the foot of its wall. Each theme places its forms (<see cref="Forms"/>) on the main dome's floor,
/// more of them the bigger the floor.
/// </summary>
internal static class ChamberLayout
{
    internal const ulong LayoutSalt = 0x6C03UL;

    private static readonly int ThemeCount = Enum.GetValues<ChamberTheme>().Length;

    /// <summary>Builds the site of <paramref name="cell"/>, which joins <paramref name="links"/> neighbors and owns
    /// <paramref name="passages"/>.</summary>
    internal static ChamberSite Build((int X, int Y, int Z) cell, in ChamberCandidate c, ChamberPassage[] passages, int links)
    {
        var rng = new SplitMix64(c.Hash ^ LayoutSalt);
        var main = MainDome(c, rng);
        var domes = new List<ChamberDome> { main };
        AddSatellites(c, main, rng, domes);

        var themes = PickThemes(c, rng);
        var forms = new List<ChamberForm>();
        var shafts = new List<ChamberShaft>();
        var box = DomeBox(domes);
        var furnish = new ChamberFurnisher(main, box, rng, forms, shafts, domes);
        foreach (var theme in themes) furnish.Place(theme);
        furnish.Scree();

        foreach (var dome in domes) box = box.Union(DomeBox(dome));
        foreach (var shaft in shafts) box = box.Union(shaft.Bounds.Grow(Pad));
        var reach = box;
        foreach (var passage in passages) reach = reach.Union(passage.Bounds.Grow(Pad));
        return new ChamberSite(cell, c, domes.ToArray(), shafts.ToArray(), passages, forms.ToArray(), themes, links, box, reach);
    }

    /// <summary>How far past a shape's own box the warp and the wall noise can move its surface, blocks.</summary>
    internal static readonly int Pad = (int)MathF.Ceiling(ChamberConfig.WarpAcross + ChamberConfig.DetailAmplitude + ChamberConfig.Blend) + 1;

    private static ChamberDome MainDome(in ChamberCandidate c, SplitMix64 rng)
    {
        var yaw = rng.NextFloat() * MathF.Tau;
        var (sin, cos) = MathF.SinCos(yaw);
        var aspect = rng.NextFloat(ChamberConfig.MinAspect, 1f);
        var leanYaw = rng.NextFloat() * MathF.Tau;
        var lean = rng.NextFloat() * ChamberConfig.MaxLean * c.Radius / MathF.Max(c.Height, 1f);
        var tiltYaw = rng.NextFloat() * MathF.Tau;
        var tilt = rng.NextFloat() * ChamberConfig.MaxFloorTilt;
        return Lobed(new ChamberDome(c.X, c.FloorY, c.Z, c.Radius, c.Radius * aspect, c.Height, cos, sin,
            MathF.Cos(leanYaw) * lean, MathF.Sin(leanYaw) * lean, MathF.Cos(tiltYaw) * tilt, MathF.Sin(tiltYaw) * tilt,
            rng.NextFloat(1f, ChamberConfig.MaxScree)), c.Hash, 0);
    }

    // The lobes come from the candidate's own hash, not the layout stream, so they leave the themes' draws alone
    private static ChamberDome Lobed(in ChamberDome dome, ulong hash, int index)
    {
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, 42 + 3 * index) * MathF.Tau);
        return dome with
        {
            LobeCount = 2 + (int)(SplitMix64.Unit(hash, 40 + 3 * index) * 3f),
            LobeAmp = MathUtils.Lerp(ChamberConfig.MinLobe, ChamberConfig.MaxLobe, SplitMix64.Unit(hash, 41 + 3 * index)),
            LobeCos = cos,
            LobeSin = sin,
        };
    }

    // Satellites stand on the main dome's rim, so the room reads as lobes of different heights and floors, not one bowl
    private static void AddSatellites(in ChamberCandidate c, in ChamberDome main, SplitMix64 rng, List<ChamberDome> domes)
    {
        var count = c.Radius < 10f ? 0 : rng.NextInt(ChamberConfig.MaxSatellites + 1);
        var angle = rng.NextFloat() * MathF.Tau;
        for (var i = 0; i < count; i++)
        {
            angle += rng.NextFloat(1.6f, 3.2f);
            var share = rng.NextFloat(ChamberConfig.SatelliteMinShare, ChamberConfig.SatelliteMaxShare);
            var radius = c.Radius * share;
            var out_ = rng.NextFloat(0.6f, 0.95f);
            var x = c.X + MathF.Cos(angle) * main.Rx * out_;
            var z = c.Z + MathF.Sin(angle) * main.Rz * out_;
            var drop = MathF.Round(rng.NextFloat(-1f, 1f) * ChamberConfig.SatelliteMaxDrop);
            var floor = MathF.Max(c.FloorY + drop,
                WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin + ChamberConfig.MaxScree + 2f);
            var height = MathF.Min(radius * rng.NextFloat(0.5f, 0.9f), c.FloorY + c.Height - floor - 1f);
            if (height < 3f) continue;
            var yaw = rng.NextFloat() * MathF.Tau;
            domes.Add(Lobed(new ChamberDome(x, floor, z, radius, radius * rng.NextFloat(ChamberConfig.MinAspect, 1f), height,
                MathF.Cos(yaw), MathF.Sin(yaw), 0f, 0f, 0f, 0f, rng.NextFloat(0.5f, ChamberConfig.MaxScree)), c.Hash, i + 1));
        }
    }

    private static ChamberTheme[] PickThemes(in ChamberCandidate c, SplitMix64 rng)
    {
        var count = c.Radius >= ChamberConfig.ThirdThemeRadius ? 3 : c.Radius >= ChamberConfig.SecondThemeRadius ? 2 : 1;
        var weights = Weights(CaveBiomes.SubBandAt((int)c.X, (int)c.FloorY + 2, (int)c.Z));
        var picked = new List<ChamberTheme>(count + 1);
        for (var i = 0; i < count; i++)
        {
            var total = 0f;
            for (var t = 0; t < ThemeCount; t++)
                if (!picked.Contains((ChamberTheme)t)) total += weights[t];
            var roll = rng.NextFloat() * total;
            for (var t = 0; t < ThemeCount; t++)
            {
                if (picked.Contains((ChamberTheme)t)) continue;
                roll -= weights[t];
                if (roll > 0f) continue;
                picked.Add((ChamberTheme)t);
                break;
            }
        }
        if (c.Radius >= ChamberConfig.AlwaysPillarRadius
            && !picked.Contains(ChamberTheme.PillarHall) && !picked.Contains(ChamberTheme.BrokenPillars))
            picked.Add(rng.NextFloat() < 0.6f ? ChamberTheme.PillarHall : ChamberTheme.BrokenPillars);
        return picked.ToArray();
    }

    // The theme weights a cave biome favors, in ChamberTheme order
    private static float[] Weights(CaveBiome biome) => biome switch
    {
        //                         Pill Brok Arch Brid Tabl Hill Spir Terr Curt Sink Slab Ledg Stac
        CaveBiome.Crystal => [2.0f, 1.0f, 0.8f, 0.6f, 0.5f, 0.6f, 4.0f, 0.6f, 2.0f, 0.6f, 0.8f, 0.8f, 0.6f],
        CaveBiome.Fungal => [1.2f, 0.6f, 0.6f, 0.5f, 4.0f, 2.0f, 0.5f, 3.0f, 0.8f, 0.6f, 1.6f, 1.0f, 1.0f],
        CaveBiome.MagmaDeep => [1.2f, 3.0f, 3.0f, 3.0f, 0.6f, 0.6f, 1.0f, 0.8f, 0.6f, 2.0f, 0.8f, 1.2f, 1.2f],
        _ => [2.0f, 1.2f, 1.2f, 1.0f, 1.2f, 1.2f, 1.2f, 1.2f, 1.2f, 1.0f, 1.0f, 1.2f, 1.2f],
    };

    private static ChamberBox DomeBox(List<ChamberDome> domes)
    {
        var box = DomeBox(domes[0]);
        for (var i = 1; i < domes.Count; i++) box = box.Union(DomeBox(domes[i]));
        return box;
    }

    private static ChamberBox DomeBox(in ChamberDome d)
    {
        var tilt = (MathF.Abs(d.TiltX) + MathF.Abs(d.TiltZ)) * d.Reach;
        return ChamberBox.Around(d.X, d.FloorY, d.Z, d.Reach, tilt + 2f, d.Height + 1f).Grow(Pad);
    }
}
