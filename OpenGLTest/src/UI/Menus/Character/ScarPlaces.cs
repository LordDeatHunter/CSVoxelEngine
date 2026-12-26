using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What the character page calls the place a scar is on, with the wearer's side as everywhere on it. GL-free.</summary>
public static class ScarPlaces
{
    public static string NameOf(Scar scar)
    {
        var place = scar.Place switch
        {
            ScarPlace.UnderEye => "Eye",
            ScarPlace.UpperArm => "Arm",
            _ => scar.Place.ToString(),
        };
        if (scar.Side is { } side) place = $"{side} {place}";
        return scar.Place == ScarPlace.UnderEye ? $"Under {place}" : place;
    }
}
