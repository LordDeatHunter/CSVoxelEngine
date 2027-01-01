namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>What a pyramid room is (<see cref="PyramidRoom"/>), which decides its size and everything inside it
/// (<see cref="PyramidRoomCells"/>).</summary>
public enum PyramidRoomKind : byte
{
    /// <summary>The hall the entrance tunnel opens into: the pyramid's one waystone on a dais in its middle
    /// (<see cref="PyramidWaystone"/>), colonnades and braziers, nothing that bites.</summary>
    Entry,
    /// <summary>A room a spiral stair climbs out of, or arrives in through its floor.</summary>
    StairHall,
    /// <summary>A hall of pillars.</summary>
    PillarHall,
    /// <summary>A tomb: sarcophagi whose mummies rise as a body comes near, and a chest.</summary>
    Tomb,
    /// <summary>A passage whose ceiling came down: banks of sand to dig or climb through, rubble.</summary>
    CollapsedPassage,
    /// <summary>A narrow ledge round a deep pit, a one-wide bridge across.</summary>
    PitGallery,
    /// <summary>A small hidden room behind a breakable false wall, with a chest.</summary>
    TreasureNiche,
    /// <summary>A decoy burial chamber up top: an empty sarcophagus on a dais, mummies and a good chest.</summary>
    FalseBurial,
    /// <summary>A lane of pressure tiles; the dart traps in its side walls shoot across it.</summary>
    DartHall,
    /// <summary>A floor of spike tiles that pop up a moment after a body steps on them.</summary>
    SpikeHall,
    /// <summary>A room whose ceiling hatches drop sand once a body walks in, while its sarcophagi's mummies rise.</summary>
    SandTrap,
    /// <summary>A straight lane a stone boulder rolls down once a plate is pressed, with alcoves to dodge into.</summary>
    BoulderRun,
    /// <summary>A floor of cracked tiles over a spike pit, a solid ledge along one wall.</summary>
    CrumbleFloor,
    /// <summary>The crypt's first room, under the long spiral stair down.</summary>
    Antechamber,
    /// <summary>The pharaoh's hall: a throne on a dais, pillars, four sarcophagi.</summary>
    BurialChamber,
    /// <summary>Behind the throne, sealed until the pharaoh dies: the treasure.</summary>
    Treasury,
}
