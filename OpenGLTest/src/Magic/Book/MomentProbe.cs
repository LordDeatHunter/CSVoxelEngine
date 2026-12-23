using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// One holder's place in a <see cref="MomentScene"/>, GL-free: the facts the moments are made of (the open sky, the
/// weather as it falls there, the night and its moon, the realm layer, the worldgen site underfoot, the water around),
/// each worked out when first asked and kept for the probe's life. <see cref="Moments"/> builds one per question.
/// </summary>
public sealed class MomentProbe(MomentScene scene, Vector3 eye, Vector3 forward)
{
    private LocalWeather? _weather;
    private float _coldness;
    private bool? _open;

    private ChunkManager Chunks => scene.Chunks;

    /// <summary>Whether the eye stands under the open sky (its sun light).</summary>
    public bool Open => _open ??= EntityLight.Sample(Chunks, eye).Sun >= BookConfig.OpenSkyLight;

    /// <summary>The weather as it shows at the eye (snow where it is cold, dust over the hot dry lands, none in hell
    /// or among the sky islands), as the sky draws it there.</summary>
    public LocalWeather Weather
    {
        get
        {
            if (_weather is { } known) return known;
            var climate = EyeClimate.TryAt(Chunks.ColumnSource, eye.X, eye.Z, out var warmth, out var wetness);
            _coldness = climate ? EyeClimate.Coldness(warmth) : 0f;
            var reach = LocalWeather.Reach(LayerClimate.AltitudeTarget(eye.Y), LayerClimate.HellTarget(eye.Y));
            var weather = LocalWeather.Resolve(scene.Weather, climate, warmth, wetness, reach);
            _weather = weather;
            return weather;
        }
    }

    /// <summary>How cold the climate at the eye is, 0..1 (0 where its column is unknown).</summary>
    public float Coldness
    {
        get
        {
            _ = Weather;
            return _coldness;
        }
    }

    /// <summary>How dark the night is, 0..1.</summary>
    public float Night => DayCycle.NightFactor(scene.Time);

    /// <summary>How visible the stars are, 0..1.</summary>
    public float Stars => StarField.Visibility(DayCycle.SunDirection(scene.Time).Y);

    /// <summary>Whether a bolt struck a moment ago in the storm over the eye.</summary>
    public bool LightningStruck => Lightning.StruckWithin(scene.Time, BookConfig.LightningRecentSeconds, Weather.Storm);

    /// <summary>How far the moon's phase is from <paramref name="phase"/> (0 new, 0.5 full), round the cycle.</summary>
    public float MoonOff(float phase)
    {
        var off = MathF.Abs(MoonPhase.Fraction(scene.Time) - phase);
        return MathF.Min(off, 1f - off);
    }

    /// <summary>The hell layer the eye is in, -1 above hell.</summary>
    public int HellLayer => LayerClimate.HellLayerIndex(eye.Y);

    /// <summary>Whether the eye is above the cloud slab, among the sky islands, with a block under the feet.</summary>
    public bool OnSkyIsland
    {
        get
        {
            if (LayerClimate.AltitudeTarget(eye.Y) < 1f) return false;
            var feet = eye.Y - Player.Camera.EyeHeight;
            var (x, _, z) = eye.BlockCell();
            for (var y = (int)MathF.Floor(feet - 0.05f); y >= (int)MathF.Floor(feet - 1.5f); y--)
                if (Chunks.TryGetCell(x, y, z, out var id, out _) && id != 0 && !BlockType.IsFluid(id)) return true;
            return false;
        }
    }

    /// <summary>Whether the eye is far under the ground: no sky light, well below the sea and above hell.</summary>
    public bool DeepUnderground =>
        HellLayer < 0 && eye.Y <= WorldGenerationConfig.SeaLevel - BookConfig.DeepCaveDepth
                      && EntityLight.Sample(Chunks, eye).Sun <= 0f && !InWater(eye.BlockCell());

    /// <summary>Whether the eye is in water with a deep column of it around (above and below together).</summary>
    public bool InDeepWater
    {
        get
        {
            var (x, y, z) = eye.BlockCell();
            if (!InWater((x, y, z))) return false;
            var cells = 1;
            for (var up = y + 1; cells < BookConfig.DeepOceanCells && InWater((x, up, z)); up++) cells++;
            for (var down = y - 1; cells < BookConfig.DeepOceanCells && InWater((x, down, z)); down--) cells++;
            return cells >= BookConfig.DeepOceanCells;
        }
    }

    /// <summary>Whether the look rests on falling water at least <see cref="BookConfig.WaterfallHeight"/> cells tall,
    /// with nothing solid in the way.</summary>
    public bool SeesWaterfall
    {
        get
        {
            const float step = 0.4f;
            var last = (int.MinValue, 0, 0);
            for (var t = 0f; t <= BookConfig.WaterfallReach; t += step)
            {
                var cell = (eye + forward * t).BlockCell();
                if (cell == last) continue;
                last = cell;
                if (!Chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)) return false;
                if (id == 0) continue;
                // Anything else in the way hides what is behind it
                if (!IsWater(id)) return false;
                if (FluidState.IsFalling(state) && FallHeight(cell) >= BookConfig.WaterfallHeight) return true;
            }
            return false;
        }
    }

    /// <summary>Whether the eye is inside a volcano's guarded caldera (its crater, or the dungeon under it).</summary>
    public bool InVolcano => VolcanoSites.InGuard(eye.X, eye.Z);

    /// <summary>Whether the eye is inside a meteor's crater.</summary>
    public bool InMeteorCrater
    {
        get
        {
            var (x, y, z) = eye.BlockCell();
            var shift = WorldFeatureConfig.MeteorCellShift;
            for (var cx = (x >> shift) - 1; cx <= (x >> shift) + 1; cx++)
            for (var cz = (z >> shift) - 1; cz <= (z >> shift) + 1; cz++)
            {
                if (!MeteorGenerator.TryGetCrater(cx, cz, out var mx, out var mz, out var radius)) continue;
                long dx = x - mx, dz = z - mz;
                if (dx * dx + dz * dz <= (long)radius * radius && HellLayer < 0 && y >= WorldGenerationConfig.SeaLevel - radius)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Whether the eye is inside a battle tower, a surface ruin or a buried ruin room.</summary>
    public bool InRuin
    {
        get
        {
            var (x, y, z) = eye.BlockCell();
            return InTower(x, y, z) || InHashedRuin(x, y, z, StructureKind.Surface) || InHashedRuin(x, y, z, StructureKind.Underground);
        }
    }

    private static bool InTower(int x, int y, int z)
    {
        var homeX = TowerPlacement.CellOf(x);
        var homeZ = TowerPlacement.CellOf(z);
        for (var cx = homeX - 1; cx <= homeX + 1; cx++)
        for (var cz = homeZ - 1; cz <= homeZ + 1; cz++)
        {
            if (!TowerPlacement.TryGetSite(cx, cz, out var site)) continue;
            long dx = x - site.CenterX, dz = z - site.CenterZ;
            if (dx * dx + dz * dz <= (long)site.Radius * site.Radius && y >= site.GroundY) return true;
        }
        return false;
    }

    private static bool InHashedRuin(int x, int y, int z, StructureKind kind)
    {
        var shift = WorldFeatureConfig.RuinCellShift;
        for (var cx = (x >> shift) - 1; cx <= (x >> shift) + 1; cx++)
        for (var cz = (z >> shift) - 1; cz <= (z >> shift) + 1; cz++)
        {
            if (!RuinPlacement.TryRollRuin(kind, cx, cz, 0, out var hash, out var rx, out var rz)) continue;
            StructureTemplate template;
            int bottom;
            if (kind == StructureKind.Surface)
            {
                if (!RuinPlacement.TryFindSurfaceSite(rx, rz, hash, out template, out var ground)) continue;
                bottom = ground + 1 - template.GroundLayer;
            }
            else if (!RuinPlacement.TryFindUndergroundSite(rx, rz, hash, out template, out bottom)) continue;
            if (Math.Abs(x - rx) <= template.Half && Math.Abs(z - rz) <= template.Half
                && y >= bottom && y <= bottom + template.Height + 1) return true;
        }
        return false;
    }

    private bool InWater((int X, int Y, int Z) cell) =>
        Chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && IsWater(id);

    // Water, not lava: a fluid that gives off no light
    private static bool IsWater(ushort id) => BlockType.IsFluid(id) && BlockType.Emission[id] == 0;

    // How many falling water cells stand in one column through `cell`
    private int FallHeight((int X, int Y, int Z) cell)
    {
        var height = 1;
        for (var y = cell.Y + 1; height < BookConfig.WaterfallHeight && Falls(cell.X, y, cell.Z); y++) height++;
        for (var y = cell.Y - 1; height < BookConfig.WaterfallHeight && Falls(cell.X, y, cell.Z); y--) height++;
        return height;
    }

    private bool Falls(int x, int y, int z) =>
        Chunks.TryGetCell(x, y, z, out var id, out var state) && IsWater(id) && FluidState.IsFalling(state);
}
