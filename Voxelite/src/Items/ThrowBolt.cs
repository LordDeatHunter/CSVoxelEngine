namespace VoxelEngine.Items;

/// <summary>
/// An item thrown with no wind-up (an item's <c>throwBolt</c>, a drift seed): each right-click sends one off straight away
/// at <paramref name="Speed"/> under <paramref name="GravityScale"/> of gravity, for at most <paramref name="LifeSeconds"/>,
/// and the next no sooner than <paramref name="CooldownSeconds"/> later. It is spent where it ends, hit or miss.
/// </summary>
public sealed record ThrowBolt(float Speed, float GravityScale, float LifeSeconds, float CooldownSeconds);
