namespace VoxelEngine.Railway;

/// <summary>
/// The section of laid track the local player points out, as the renderer draws it: which it is, how far it is broken
/// (0..1) and how far a blow just landed lifts it (0..1). GL-free.
/// </summary>
public readonly record struct TrackMark(int SpanId, TrackSection Section, float Progress = 0f, float Pop = 0f);
