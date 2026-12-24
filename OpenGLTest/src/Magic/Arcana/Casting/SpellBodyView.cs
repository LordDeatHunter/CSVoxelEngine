using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>What is drawn of one <see cref="SpellBody"/>, as plain data: the same on the side that simulates it and
/// on a client that only mirrors it (<see cref="Networking.SpellBodiesCodec"/>).</summary>
/// <param name="Id">The body's id, stable for its life.</param>
/// <param name="Sprite">Its sprite (<see cref="SpellLook"/>).</param>
/// <param name="Position">Its center.</param>
/// <param name="Velocity">Its velocity, which a mirror moves it by between two snapshots.</param>
/// <param name="Radius">Its radius in blocks.</param>
/// <param name="ColorSrgb">Its sRGB color.</param>
/// <param name="Shape">How it is drawn beyond a plain sprite (<see cref="SpellBodyShapes"/>).</param>
public readonly record struct SpellBodyView(int Id, byte Sprite, Vector3 Position, Vector3 Velocity, float Radius,
    Vector3 ColorSrgb, SpellBodyShape Shape = SpellBodyShape.Sprite);
