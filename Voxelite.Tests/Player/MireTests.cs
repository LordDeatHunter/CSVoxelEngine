using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Mires;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The one rule of ground that swallows a body (<see cref="MireRules"/>), for every block that has it: who
/// struggles goes under, and slow walking gets out again from any depth.</summary>
public sealed class MireTests
{
    public MireTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const int Top = 8;
    // The pit's cells run from here to 15 - PitMin on x and z
    private const int PitMin = 5;

    public static TheoryData<string> Mires()
    {
        TestContent.EnsureLoaded();
        var names = new TheoryData<string>();
        foreach (var type in BlockType.ById)
            if (type?.Mire != null) names.Add(type.Name);
        return names;
    }

    // Solid stone up to Top with a pit of the mire four deep in the middle, a body standing on its middle
    private static ChunkManager Pit(string mire, out Camera camera)
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var (stone, fill) = (ContentRegistry.RequireBlock("stone").Id, ContentRegistry.RequireBlock(mire).Id);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 1; y <= Top; y++)
        {
            var inside = x >= PitMin && x <= 15 - PitMin && z >= PitMin && z <= 15 - PitMin && y > Top - 4;
            chunks.Chunks[Vector3.Zero].SetBlockRaw(x, y, z, inside ? fill : stone, 0);
        }
        camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(8f, Top + 1f + Camera.EyeHeight, 8f), yaw: 0f, pitch: 0f);
        return chunks;
    }

    private static float Depth(Camera camera) => Top + 1f - (camera.Position.Y - Camera.EyeHeight);

    private static bool Under(Camera camera, ChunkManager chunks) => MireContact.Covers(camera.Position, chunks, out _);

    // Walks slowly at the bank until the body stands on it; whether its head ever went under on the way
    private static bool WalkOut(Camera camera, ChunkManager chunks, float seconds)
    {
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W]);
        var under = false;
        for (var t = 0f; t < seconds && !(Depth(camera) <= 0.01f && camera.Position.X > 16 - PitMin); t += Dt)
        {
            camera.Update(Dt, keys, chunks);
            under |= Under(camera, chunks);
        }
        Assert.True(Depth(camera) <= 0.01f && camera.Position.X > 16 - PitMin,
            $"still {Depth(camera)} deep at x={camera.Position.X} after {seconds} s");
        return under;
    }

    [Theory]
    [MemberData(nameof(Mires))]
    public void SlowWalkingAlwaysGetsOut(string mire)
    {
        var chunks = Pit(mire, out var camera);
        var idle = new ScriptedKeyboard();
        for (var i = 0; i < 60 * 60; i++) camera.Update(Dt, idle, chunks);
        Assert.True(Depth(camera) > 0.3f, "a minute standing in it sank nothing");
        Assert.False(Under(camera, chunks), "standing still went under");

        Assert.False(WalkOut(camera, chunks, 60f), "slow walking went under");
    }

    [Theory]
    [MemberData(nameof(Mires))]
    public void StrugglingGoesUnderAndCanStillWalkOutOfIt(string mire)
    {
        var chunks = Pit(mire, out var camera);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space]);
        for (var i = 0; i < 60 * 20 && !Under(camera, chunks); i++) camera.Update(Dt, keys, chunks);
        Assert.True(Under(camera, chunks), $"twenty seconds of struggling left it {Depth(camera)} deep");

        WalkOut(camera, chunks, 60f);
    }
}
