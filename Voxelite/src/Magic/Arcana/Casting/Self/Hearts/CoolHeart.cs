namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Frost on yourself: the burning ends, the fires at your feet go out and the heat gauge cools (<see cref="SelfEffects.Cool"/>).</summary>
internal sealed class CoolHeart : ISelfHeart
{
    public string Id => "spikes";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Cool(cast);
    }
}
