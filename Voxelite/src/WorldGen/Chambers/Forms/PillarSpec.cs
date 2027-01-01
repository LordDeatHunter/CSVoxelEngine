namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// The proportions of one <see cref="PillarForm"/>: standing at (<see cref="X"/>, <see cref="Z"/>) from
/// <see cref="FloorY"/> to <see cref="RoofY"/>, <see cref="Waist"/> in radius at its narrowest, swelling by
/// <see cref="FootFlare"/> and <see cref="HeadFlare"/> of its waist into the floor and the roof, its axis leaning by
/// (<see cref="LeanX"/>, <see cref="LeanZ"/>) per block. <see cref="Flutes"/> grooves <see cref="FluteDepth"/> of the
/// waist deep run down it, turning by <see cref="Twist"/> radians per block (which also winds twin stems round each
/// other); <see cref="TwinSpread"/> above 0 splits the shaft into two stems that far (in waists) off the axis. A broken
/// pillar keeps a stump below <see cref="StumpTop"/> and a tooth above <see cref="ToothBottom"/>.
/// </summary>
internal readonly record struct PillarSpec(float X, float Z, float FloorY, float RoofY, float Waist, float FootFlare,
    float HeadFlare, float LeanX, float LeanZ, int Flutes, float FluteDepth, float Twist, float TwinSpread, float StumpTop,
    float ToothBottom, ulong Hash)
{
    /// <summary>Whether the pillar is snapped into a stump and a tooth.</summary>
    public bool Broken => StumpTop < ToothBottom;

    /// <summary>The radius of the disc of floor it stands on, its foot's swell and roughness included.</summary>
    public float Footprint => Waist * (1.2f + FootFlare) * (1f + ChamberFormConfig.PillarRoughness) + 0.5f;
}
