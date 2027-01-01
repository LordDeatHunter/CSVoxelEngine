using System;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>Which attachments of a pass its draws also sample.</summary>
[Flags]
internal enum FeedbackLoops : byte { None = 0, Color0 = 1, Color1 = 2, Depth = 4 }
