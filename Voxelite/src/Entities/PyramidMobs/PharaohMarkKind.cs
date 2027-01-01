namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>What a <see cref="PharaohMark"/> announces. Four bits on the wire (<see cref="Networking.NetPharaohMark"/>).</summary>
public enum PharaohMarkKind : byte
{
    /// <summary>A cut of the khopesh: the fan before him.</summary>
    Cut,

    /// <summary>The combo's first ending: straight down before him.</summary>
    Cleave,

    /// <summary>The combo's second ending: all round him.</summary>
    Spin,

    /// <summary>Where he forms out of the sand again, with a cut all round.</summary>
    Landing,

    /// <summary>The line the spectral crook drags along.</summary>
    Crook,

    /// <summary>The thrown khopesh: straight out, back round a bow.</summary>
    Blade,

    /// <summary>An obelisk: strikes where it breaks out of the floor, then stands for the rest of its time.</summary>
    Obelisk,

    /// <summary>A sunbeam low over the floor from an obelisk, still or turning.</summary>
    Beam,

    /// <summary>A stream of scarabs that runs after a fighter.</summary>
    Swarm,

    /// <summary>The sandstorm: the whole hall but its eye, which wanders.</summary>
    Storm,

    /// <summary>One flare of the sun disc under the ceiling: the whole hall but the shadows of the obelisks.</summary>
    Judgment,
}
