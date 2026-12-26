using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A kind of puzzle a garden's puzzle rooms can hold, or what hides a floor's key
/// (<see cref="GardenPuzzleKinds.Falls"/>). One stateless object per kind, listed in
/// <see cref="GardenPuzzleKinds.All"/>; adding a kind is this class, its living part and one line there. It has two halves:
/// <list type="bullet">
/// <item><see cref="Fits"/> and <see cref="Furnish"/> are worldgen: pure functions of the room sketch they are handed (the
/// layout and a stream of the garden's hash), run on any thread and on a client, which has no seed. They must never ask
/// the world's noise or any state.</item>
/// <item><see cref="Wake"/> builds the part that lives in the simulation: it takes the players' uses and steps, ticks and
/// decides when the room is solved.</item>
/// </list>
/// The rules every kind keeps: what it needs to be solved is in its room or in a place its hints were put, never behind
/// itself; a wrong try only ever sets it back to its start, so nobody can lock it; and two players at it at once are never
/// worse off than one.
/// </summary>
public interface IGardenPuzzle
{
    /// <summary>The kind's name in saves, on the wire and in a scenario. Never changed once released.</summary>
    string Name { get; }

    /// <summary>Whether it is furnished before every other puzzle of its floor, because it needs a wall of its room to itself
    /// before anybody's mural hangs there. What it needs then lies behind no other puzzle.</summary>
    bool LaysFirst => false;

    /// <summary>Whether it is furnished after every other puzzle of its floor, because its answer depends on what those set
    /// out. Its room's hints may then lie behind any of them.</summary>
    bool LaysLast => false;

    /// <summary>Whether a floor may hold it only once, even when no other kind fits.</summary>
    bool IsOncePerFloor => false;

    /// <summary>Whether it fills the nook behind its room's wall itself; any other nook gets a chest or a mural.</summary>
    bool FillsNook => false;

    /// <summary>Whether the climb room (<see cref="GardenSpace.IsTall"/>) is always given it, where it fits.</summary>
    bool TakesTallRoom => false;

    /// <summary>Whether the room can hold it: its size, its height, its doorways, its nook. Asked before any puzzle of the
    /// floor is furnished; what is true then stays true, since no other puzzle writes into the room's open floor.</summary>
    bool Fits(GardenRoomSketch room);

    /// <summary>Furnishes the room: writes its cells, names its pieces, sets the answer and asks for its hints.</summary>
    void Furnish(GardenRoomSketch room);

    /// <summary>The living part of a room furnished with this kind, as it starts.</summary>
    LivePuzzle Wake(GardenPuzzleRoom room);
}
