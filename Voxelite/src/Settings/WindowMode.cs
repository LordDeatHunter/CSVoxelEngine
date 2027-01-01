namespace VoxelEngine.Settings;

/// <summary>How the game sits on its monitor; the order is the settings row's.</summary>
public enum WindowMode
{
    /// <summary>A window with a border, of the picked resolution.</summary>
    Windowed,

    /// <summary>A window without a border over the whole monitor, at the desktop's resolution.</summary>
    Borderless,

    /// <summary>The monitor to itself, at the desktop's resolution.</summary>
    Fullscreen,
}
