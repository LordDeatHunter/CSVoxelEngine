using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// How a spell travels when an aspect sits in the circle's heart (an aspect file's <c>heart</c>): the form and its base
/// numbers, before the ring's traits scale them. A fused aspect in the heart uses its first parent's form.
/// </summary>
/// <param name="Form">The form's key (<c>spray</c>, <c>boulder</c>, ...), what a form session switches on.</param>
/// <param name="Noun">The noun a spell's generated name ends with (<c>Spray</c>).</param>
/// <param name="Text">What the form is, for the docs and a description (<c>a spray of flame</c>).</param>
/// <param name="Held">Whether it is held (a stream that lasts while the button is down); every other form can be charged.</param>
/// <param name="Cost">Base mana cost; for a held form, per second.</param>
/// <param name="Power">Base damage or force.</param>
/// <param name="Reach">Base reach in blocks.</param>
/// <param name="Size">Base radius or width in blocks.</param>
/// <param name="Duration">Base duration in seconds (0 for an instant form).</param>
/// <param name="Self">What the heart does cast on yourself (sneak + right-click), one sentence
/// (<c>Your skin turns to stone ...</c>).</param>
public sealed record HeartForm(string Form, string Noun, string Text, bool Held, float Cost, float Power, float Reach,
    float Size, float Duration, string Self)
{
    /// <summary>The trait ids <see cref="Text"/> already says (<c>a ring pulse that passes through walls</c> says phase):
    /// a description leaves their verbs out, so nothing is said twice.</summary>
    public IReadOnlyList<string> Says { get; init; } = [];
}
