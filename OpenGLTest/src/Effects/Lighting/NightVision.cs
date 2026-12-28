using System.Numerics;

namespace VoxelEngine.Effects.Lighting;

/// <summary>
/// What night vision (<c>GearAbility.NightVision</c>) does to the light of the wearer's own view: every surface shows at least
/// <see cref="GearConfig.NightVisionLight"/>, a flat light with a green cast. The world shader folds it into a fragment's light
/// by the root of the sum of the squares (<c>NightVision</c> in <c>test-fragment.glsl</c>), so the dark is lifted, a bright
/// place keeps its own light and there is no edge between the two. GL-free.
/// </summary>
public static class NightVision
{
    private static readonly Vector3 Full = ColorSpace.SrgbToLinear(GearConfig.NightVisionLight);

    /// <summary>The fade (0..1) after <paramref name="deltaTime"/> more seconds with the goggles worn or not.</summary>
    public static float Step(float fade, bool worn, float deltaTime) =>
        MathUtils.Clamp01(fade + (worn ? deltaTime : -deltaTime) / GearConfig.NightVisionFadeSeconds);

    /// <summary>The linear light at <paramref name="fade"/>, exactly zero at 0.</summary>
    public static Vector3 Light(float fade) => Full * MathUtils.SmoothStep(fade);
}
