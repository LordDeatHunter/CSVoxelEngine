namespace VoxelEngine.Map.Markers;

/// <summary>One kind of thing the HUD compass points at.</summary>
/// <param name="Key">What it is known by, in the settings too (<see cref="CompassKinds.KeyOf"/>).</param>
/// <param name="Label">Its name in the compass panel.</param>
/// <param name="Pin">A pin of the kind, drawn as its icon there.</param>
public readonly record struct CompassKind(string Key, string Label, MapPin Pin);
