namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>What a stretch of a lake's shore is shaped into (<see cref="ShoreFormLayout"/>).</summary>
internal enum ShoreFormKind
{
    /// <summary>A plain stretch of shore.</summary>
    Calm,
    /// <summary>A low tongue narrowing to a neck and swelling into a round, wooded knob, almost an island.</summary>
    Knob,
    /// <summary>A long thin low tongue, often with a chain of islets off its tip.</summary>
    Tongue,
    /// <summary>A low spit whose end curls back along the shore and all but closes off a bay.</summary>
    Hook,
    /// <summary>A steep hill of rock and forest dropping straight into deep water.</summary>
    Headland,
    /// <summary>A round bay dug back into the land behind a narrower mouth.</summary>
    Bay,
    /// <summary>A narrow arm of water winding inland.</summary>
    Inlet,
    /// <summary>One or a few islands standing clear of the shore.</summary>
    Islands,
}
