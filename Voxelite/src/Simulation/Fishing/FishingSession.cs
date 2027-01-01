using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// One player's fishing on the authoritative side (<see cref="FishingManager"/>): the angler, its lure while one is out,
/// the fish the lure draws or has hooked, the reel minigame while it runs with the buttons the angler holds, and the
/// finished game's last bar, shown for <see cref="FishingConfig.ResultShowSeconds"/>. Main thread only.
/// </summary>
internal sealed class FishingSession(PlayerContext angler)
{
    /// <summary>Who fishes.</summary>
    public PlayerContext Angler { get; } = angler;

    /// <summary>The cast lure, null once it is reeled in.</summary>
    public FishingLure? Lure { get; set; }

    /// <summary>The fish the lure draws, or has hooked while <see cref="Game"/> runs.</summary>
    public Fish? Drawn { get; set; }

    /// <summary>Seconds <see cref="Drawn"/> has been on its way to the lure or, once there (<see cref="DrawnClose"/>),
    /// nosed about it without biting.</summary>
    public float DrawnSeconds { get; set; }

    /// <summary>Whether <see cref="Drawn"/> has reached the lure.</summary>
    public bool DrawnClose { get; set; }

    /// <summary>Seconds until the lure next looks for a fish to draw.</summary>
    public float AttractIn { get; set; }

    /// <summary>The reel minigame, while a fish is on.</summary>
    public FishingMinigame? Game { get; set; }

    /// <summary>Whether the angler holds the minigame's left button.</summary>
    public bool Left { get; set; }

    /// <summary>Whether the angler holds the minigame's right button.</summary>
    public bool Right { get; set; }

    /// <summary>The last bar of a finished game, shown while <see cref="ResultSeconds"/> runs.</summary>
    public FishingBarState? Result { get; set; }

    /// <summary>Seconds the finished game's bar stays up.</summary>
    public float ResultSeconds { get; set; }

    /// <summary>Whether nothing is left to keep: no lure out and no result showing.</summary>
    public bool IsOver => Lure == null && ResultSeconds <= 0f;
}
