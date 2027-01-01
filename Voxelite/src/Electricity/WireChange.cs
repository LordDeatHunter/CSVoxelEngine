namespace VoxelEngine.Electricity;

/// <summary>One change of the authoritative <see cref="WireGraph"/> its clients have to hear of: the wire
/// <paramref name="Id"/> was hung or taken down.</summary>
public readonly record struct WireChange(int Id, bool Hung);
