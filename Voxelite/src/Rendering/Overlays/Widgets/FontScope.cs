using System;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// What <see cref="UIRenderer.UseFont"/> returns: disposing it puts back the font that was active before, so a
/// <c>using</c> block draws in one face and leaves the next draw as it found it.
/// </summary>
internal readonly struct FontScope(UIRenderer ui, UiFont previous) : IDisposable
{
    public void Dispose() => ui.TextFont = previous;
}
