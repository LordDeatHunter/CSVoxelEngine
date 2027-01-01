namespace VoxelEngine.Whips;

/// <summary>
/// What makes an item a whip (item JSON <c>whip</c>, with <c>"attack": "whip"</c>): how far and how hard its one lash
/// strikes, how long it is wound up, and what the lash is made of. Read by the attack loop and the server
/// (<see cref="WhipAttack"/>), the animation (<see cref="WhipGuide"/>) and the renderer.
/// </summary>
/// <param name="Range">How far the lash reaches from the eye, in blocks.</param>
/// <param name="Damage">What a lash held to the full deals.</param>
/// <param name="WindupSeconds">Seconds of a hold that only wind the whip up: let go in them, it strikes nothing.</param>
/// <param name="FullSeconds">Seconds of a hold after which the lash is at its strongest and goes by itself.</param>
/// <param name="Segments">How many pieces the lash is drawn and moved as.</param>
/// <param name="Thickness">How thick the lash is where it leaves the handle, in blocks.</param>
/// <param name="TipThickness">How thick it is at its tip, in blocks.</param>
/// <param name="SegmentModel">The Blockbench project of one piece: a block long along +Y from its base and a block wide,
/// squeezed to the piece's length and thickness.</param>
/// <param name="Knot">What sits on every so many pieces (a barb), or null.</param>
/// <param name="TipModel">The project at the lash's end, drawn at the handle's scale with its base at the origin and its
/// point toward +Y, or null for a bare end.</param>
/// <param name="TipLength">How long that end is as drawn, in blocks: the last of the range, 0 for a bare one.</param>
/// <param name="SoundPitch">The pitch its sounds are played at, 1 being as recorded: a heavy whip sounds lower.</param>
public sealed record WhipProfile(float Range, float Damage, float WindupSeconds, float FullSeconds, int Segments,
    float Thickness, float TipThickness, string SegmentModel, WhipKnot? Knot, string? TipModel, float TipLength,
    float SoundPitch)
{
    /// <summary>The share of a full hold, 0..1, <paramref name="heldSeconds"/> of holding are worth: 0 until the wind-up is
    /// over.</summary>
    public float ShareOf(float heldSeconds) =>
        MathUtils.InverseLerp(WindupSeconds, FullSeconds, heldSeconds);

    /// <summary>The damage of a lash let go at <paramref name="share"/> of the full hold.</summary>
    public float DamageAt(float share) => Damage * MathUtils.Lerp(WhipConfig.EarlyDamageShare, 1f, share);

    /// <summary>Seconds from one full lash to the next while the button stays held.</summary>
    public float CycleSeconds => FullSeconds + WhipConfig.LashSeconds + WhipConfig.RestSeconds;

    /// <summary>How thick the lash is <paramref name="along"/> (0 at the handle, 1 at the tip) it, in blocks.</summary>
    public float ThicknessAt(float along) => MathUtils.Lerp(Thickness, TipThickness, along);
}

/// <summary>What sits along a whip's lash: the project at <paramref name="Model"/>, centered on its origin with the lash
/// running along its +Y, on every <paramref name="Every"/>th piece.</summary>
public sealed record WhipKnot(string Model, int Every);
