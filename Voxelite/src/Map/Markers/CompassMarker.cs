namespace VoxelEngine.Map.Markers;

/// <summary>One icon of the HUD compass: its kind (<see cref="CompassKinds.KeyOf"/>), the pin it points at and how many
/// blocks away that is over the ground.</summary>
public readonly record struct CompassMarker(string Kind, MapPin Pin, float Distance);
