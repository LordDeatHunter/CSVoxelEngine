namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// What a heart does cast on yourself: one class with a parameterless constructor anywhere in the game assembly,
/// found by <see cref="SelfHearts"/> through its <see cref="Id"/>, the heart's <c>form</c> key (a fused heart casts its
/// first parent's form, so it gets that heart's effect and adds its own traits). Stateless: everything about one self
/// cast arrives in the <see cref="SelfCast"/>, on the authoritative side. See "Casting on yourself" in
/// <c>docs/agents/arcana.md</c>.
/// </summary>
internal interface ISelfHeart
{
    /// <summary>The heart form key this class answers to (<see cref="Content.Arcana.HeartForm.Form"/>).</summary>
    string Id { get; }

    /// <summary>The heart's own effect on <see cref="SelfCast.Target"/>, at <see cref="SelfCast.HeartStrength"/>.</summary>
    void Cast(SelfCast cast);
}
