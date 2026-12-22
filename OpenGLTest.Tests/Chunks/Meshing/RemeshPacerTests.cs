using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>Far chunks that already show a mesh rebuild once per interval; nothing else ever waits, and no change is lost.</summary>
public sealed class RemeshPacerTests
{
    private const float Far = StreamingConfig.PromptRemeshRadiusSq + 1;
    private const long Key = 7;

    private long _now = 100_000;
    private readonly RemeshPacer _pacer;
    private readonly Chunk _chunk;

    public RemeshPacerTests()
    {
        TestContent.EnsureLoaded();
        _pacer = new RemeshPacer { Clock = () => _now };
        _chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
    }

    [Fact]
    public void AFirstMeshNeverWaits()
    {
        _pacer.NoteStart(Key, _chunk);
        Assert.False(_pacer.Defers(Key, _chunk, Far));
    }

    [Fact]
    public void ANearChunkNeverWaits()
    {
        _chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        _pacer.NoteStart(Key, _chunk);
        Assert.False(_pacer.Defers(Key, _chunk, StreamingConfig.PromptRemeshRadiusSq));
    }

    [Fact]
    public void RepeatedChangesToAFarChunkComeBackOnceWhenTheIntervalEnds()
    {
        _chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        _pacer.NoteStart(Key, _chunk);
        for (var i = 0; i < 3; i++) Assert.True(_pacer.Defers(Key, _chunk, Far));
        Assert.True(_pacer.IsWaiting(Key));
        Assert.False(_pacer.TakeDue(out _));

        _now += StreamingConfig.FarRemeshIntervalMs;
        Assert.True(_pacer.TakeDue(out var key));
        Assert.Equal(Key, key);
        Assert.False(_pacer.TakeDue(out _));
        Assert.False(_pacer.Defers(Key, _chunk, Far));
    }

    [Fact]
    public void ABuildStartedMeanwhileCoversTheWaitingChange()
    {
        _chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        _pacer.NoteStart(Key, _chunk);
        Assert.True(_pacer.Defers(Key, _chunk, Far));
        _pacer.NoteStart(Key, _chunk);
        _now += StreamingConfig.FarRemeshIntervalMs;
        Assert.False(_pacer.TakeDue(out _));
    }

    [Fact]
    public void AForgottenChunkNeverComesBack()
    {
        _chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        _pacer.NoteStart(Key, _chunk);
        Assert.True(_pacer.Defers(Key, _chunk, Far));
        _pacer.Forget(Key);
        _now += StreamingConfig.FarRemeshIntervalMs;
        Assert.False(_pacer.TakeDue(out _));
    }
}
