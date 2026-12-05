namespace VoxelEngine.Settings;

/// <summary>
/// The Shadow Quality option's levels (<see cref="GraphicsOptions.ShadowQuality"/>), cheapest first. They change the
/// far shadow cascade, the one past the near box: High re-renders its cached map as soon as the sun has turned half
/// a far texel (the factory look); Medium lets it lag the sun a little more and age longer, for far fewer re-renders;
/// Low draws no far cascade, so shadows end with the near box. Below High the chunk casters' leaf alpha test also
/// samples the atlas without anisotropy (<see cref="AnisotropicCasters"/>); the near cascade is otherwise the same at
/// every level.
/// </summary>
public static class ShadowQualities
{
    public const int Low = 0;
    public const int Medium = 1;
    public const int High = 2;

    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = ["Low", "Medium", "High"];

    /// <summary>Whether the shadow casters' alpha test samples the block atlas with its anisotropic filtering (High), or
    /// with the same filtering minus the anisotropy, about a third of the near cascade's cost cheaper where leaves cast.</summary>
    public static bool AnisotropicCasters(int level) => level >= High;
}
