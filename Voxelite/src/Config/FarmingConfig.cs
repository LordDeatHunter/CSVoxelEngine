namespace VoxelEngine.Config;

/// <summary>Farming tuning: how far farmland reaches for water (<c>FarmlandMoisture</c>).</summary>
public static class FarmingConfig
{
    // Farmland is wet while its fluid (water) stands within FarmlandWaterReach blocks of it horizontally (a square,
    // as in Minecraft), on its own level or one above; a dry cell grows nothing
    public const int FarmlandWaterReach = 4;

    // One use of ash (ItemUseAction.Grow) grows an unripe crop this many stages toward ripe, never past it
    public const int AshCropStages = 2;
}
