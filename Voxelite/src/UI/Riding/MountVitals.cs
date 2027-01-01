using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.UI.Riding;

/// <summary>
/// What the HUD shows of the mount the local player sits on (in either seat): its name, its kind (for its icon), its
/// health and its stamina as shares, and whether it is out of breath. GL-free; built once a frame.
/// </summary>
public readonly record struct MountVitals(string Name, string Kind, float HealthShare, float StaminaShare, bool Exhausted)
{
    /// <summary>The readout of <paramref name="mount"/>, or null when the player rides nothing.</summary>
    public static MountVitals? Of(Animal? mount)
    {
        if (mount == null) return null;
        var health = mount.MaxHealth > 0 ? MathUtils.Clamp01(mount.Health / (float)mount.MaxHealth) : 0f;
        return new MountVitals(mount.LabelName, mount.Type.Name, health, mount.Stamina?.Fraction ?? 1f,
            mount.Stamina?.IsExhausted == true);
    }
}
