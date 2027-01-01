namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>One hall of the underground jungle: a disc of <paramref name="Radius"/> round its center under a roof
/// <paramref name="Height"/> over its floor, with the side pockets off its wall and the hash its ways draw from. A
/// pure function of its cell and the seed (<see cref="JungleHalls"/>).</summary>
internal sealed record JungleHall(float X, float Z, float Radius, float Height, ulong Hash, JunglePocket[] Pockets);

/// <summary>A low side pocket off a hall's wall.</summary>
internal readonly record struct JunglePocket(float X, float Z, float Radius, float Height);

/// <summary>The way between two neighboring halls: a strip round the line between their centers, narrowest midway.</summary>
internal readonly record struct JungleWay(float X0, float Z0, float X1, float Z1, float HalfWidth, float Height);
