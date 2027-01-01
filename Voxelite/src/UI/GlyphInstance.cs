using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// One screen-space draw of a single glyph: its atlas UV rect and where to place it. Produced by
/// <see cref="FontMetrics.Layout"/>; the caller batches every glyph of a run into one dynamic
/// vertex buffer and draws it through the UI shader in a single call.
/// </summary>
public readonly record struct GlyphInstance(Vector2 Center, Vector2 Size, UvRect Uv);
