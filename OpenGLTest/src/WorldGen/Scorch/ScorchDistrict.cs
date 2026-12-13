namespace VoxelEngine.WorldGen.Scorch;

/// <summary>The anomaly a district of the scorchlands is dominated by (<see cref="ScorchDistricts"/>).</summary>
internal enum ScorchDistrict
{
    /// <summary>The ground broken into lifted, tilted, cracked blocks (<see cref="ScorchRelief"/>).</summary>
    Shattered,

    /// <summary>A dense network of deep fissures, lava glowing in many floors.</summary>
    Fissured,

    /// <summary>Blast craters rim to rim, glassy floors, rocks hanging over them.</summary>
    Cratered,

    /// <summary>Upthrust ridges with sheer scarps and toothed crests, obsidian shards on them.</summary>
    Ridged,

    /// <summary>Collapsed sinkholes with lava pools at their feet.</summary>
    Sinkholes,

    /// <summary>Ash dunes crossed by glass scars, lone shards standing in them.</summary>
    Dunes,

    /// <summary>Tilted basalt slabs, low ends buried, high ends overhanging.</summary>
    Slabs,

    /// <summary>A forest of leaning obsidian needles.</summary>
    Shards,
}
