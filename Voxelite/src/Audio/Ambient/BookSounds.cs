using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The books in every hand near this side: the quill scratching while a study's ink draws, the page turning after it, and the
/// chime of an aspect another player learned (this player's own is <see cref="App.BookInput"/>'s, which hears the studies of
/// the open menu too). Read off the pose every side shows, so nothing is sent. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class BookSounds(World world)
{
    private sealed class Motion
    {
        public float Turn = -1f;
        public float Burst = -1f;
    }

    private readonly Dictionary<BookPose, Motion> _books = [];

    /// <summary>One frame of every book.</summary>
    internal void Tick()
    {
        // A player who left takes the book along
        if (_books.Count > world.Others.Players.Count + 1) _books.Clear();
        Follow(world.Player.Book, world.Camera.Position, own: true);
        foreach (var remote in world.Others.Players) Follow(remote.Model.Book, remote.Eye, own: false);
    }

    private void Follow(BookPose book, Vector3 eye, bool own)
    {
        if (!_books.TryGetValue(book, out var before)) _books[book] = before = new Motion();
        if (book.Holding && book.Scanning) world.Sounds.Hold(SfxLibrary.QuillScratchGroup, eye, range: AudioConfig.BookRangeBlocks);
        // A motion that starts anew while the last still runs steps back
        if (book.Turn >= 0f && (before.Turn < 0f || book.Turn < before.Turn))
            world.Sounds.PlayAt(SfxLibrary.PageTurnGroup, eye, range: AudioConfig.BookRangeBlocks);
        if (!own && book.Burst >= 0f && (before.Burst < 0f || book.Burst < before.Burst))
            world.Sounds.PlayAt(SfxLibrary.AspectLearnedGroup, eye, range: AudioConfig.BookRangeBlocks);
        (before.Turn, before.Burst) = (book.Turn, book.Burst);
    }
}
