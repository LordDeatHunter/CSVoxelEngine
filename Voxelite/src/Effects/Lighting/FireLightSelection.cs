using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Effects.Lighting;

/// <summary>
/// Which of the world's dynamic point lights the shader gets when there are more than it has slots for: the ones
/// nearest the eye, so the lanterns and fires around the player shine whatever order the world lists them in or
/// how many burn farther off (an outpost's lanterns come by the dozen). GL-free and allocation-free.
/// </summary>
public static class FireLightSelection
{
    /// <summary>
    /// Writes the indices of the <paramref name="picked"/>.Length lights of <paramref name="lights"/> nearest
    /// <paramref name="eye"/> into <paramref name="picked"/>, nearest first, and returns how many it wrote (fewer
    /// than the span's length when there are fewer lights).
    /// </summary>
    public static int Nearest(IReadOnlyList<FireLight> lights, Vector3 eye, Span<int> picked)
    {
        // Burning fuses can already occupy every slot when the first charge in a chain detonates.
        if (picked.IsEmpty) return 0;
        Span<float> distances = stackalloc float[picked.Length];
        var count = 0;
        for (var i = 0; i < lights.Count; i++)
        {
            var distance = Vector3.DistanceSquared(lights[i].Cell, eye);
            if (count == picked.Length && distance >= distances[count - 1]) continue;

            // Insertion sort into the (at most picked.Length long) ordered prefix, dropping the farthest when full
            var at = count < picked.Length ? count++ : count - 1;
            while (at > 0 && distances[at - 1] > distance)
            {
                distances[at] = distances[at - 1];
                picked[at] = picked[at - 1];
                at--;
            }
            distances[at] = distance;
            picked[at] = i;
        }
        return count;
    }
}
