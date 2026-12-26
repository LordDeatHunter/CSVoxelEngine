using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The mobs waiting in the gardens' rooms (<see cref="GardenGarrison"/>), on the authoritative side. A room's are set down
/// once a player comes near it while it is unfinished, those that hide hidden; one that was let go because everybody left
/// comes back with the next visit, a beaten one does not, nor after a reload: the mobs themselves are never saved, the beaten
/// ones' posts are (<see cref="Capture"/>). The thornlings a wrong note calls out from under a puzzle's flowers
/// (<see cref="HideThornling"/>) are its own too, at most one living to a flower. The mobs come from the world's garden mob manager through <see cref="SpawnMob"/>; without it every room
/// is empty. Main thread only.
/// </summary>
public sealed class GardenGarrisons
{
    // One mob of a room: its kind, the mob while it is in the world, and whether it was beaten
    private sealed class Post(string kind)
    {
        internal string Kind { get; } = kind;
        internal Mob? Mob { get; set; }
        internal bool Beaten { get; set; }
    }

    private readonly Dictionary<(GardenRecord Record, int Room), Post[]> _posts = [];
    private readonly Dictionary<(GardenRecord Record, GardenCell Flower), Mob> _underFlowers = [];
    private readonly List<Vector3> _taken = [];

    /// <summary>Sets one garden mob of the named kind down with its feet at a point, hidden when its kind hides; null when
    /// the ground there is not loaded, the spot is not free or the world takes none.</summary>
    public Func<string, Vector3, Mob?>? SpawnMob { get; set; }

    /// <summary>Whether <paramref name="mob"/> guards a room or came from under a flower, which no save keeps.</summary>
    public bool Owns(Mob mob)
    {
        foreach (var thornling in _underFlowers.Values)
            if (thornling == mob) return true;
        foreach (var posts in _posts.Values)
            foreach (var post in posts)
                if (post.Mob == mob) return true;
        return false;
    }

    internal void Update(GardenRecord record, IReadOnlyList<IMobTarget> targets)
    {
        if (SpawnMob == null) return;
        foreach (var room in record.Site.Layout.Spaces)
        {
            if (room.Purpose is not (GardenRoomPurpose.Key or GardenRoomPurpose.Puzzle)) continue;
            if (_posts.TryGetValue((record, room.Index), out var known)) Muster(known);
            if (!record.Progress.IsFinished(room.Index) && IsAnyoneNear(record.Site, room, targets))
                Fill(record.Site, room, PostsOf(record, room), targets);
        }
    }

    /// <summary>Hides a thornling in the ground of the record's garden at <paramref name="flower"/>, where it stays put until
    /// <see cref="WakeThornling"/>. Nothing while the one from there still lives, so failing again never piles them
    /// up.</summary>
    internal void HideThornling(GardenRecord record, GardenCell flower)
    {
        if (SpawnMob == null) return;
        if (_underFlowers.TryGetValue((record, flower), out var last) && !last.IsDead && !last.IsDying) return;
        var (x, z) = record.Site.ToWorld(flower.U, flower.V);
        var feet = new Vector3(x + 0.5f, flower.Y, z + 0.5f);
        if (SpawnMob(GardenWaves.Thornling, feet) is not { } mob) return;
        mob.WanderAnchor = feet;
        if (mob is GardenMob hidden) hidden.IsHeld = true;
        _underFlowers[(record, flower)] = mob;
    }

    /// <summary>Calls the thornling held under <paramref name="flower"/> out; nothing for one that is up already.</summary>
    internal void WakeThornling(GardenRecord record, GardenCell flower)
    {
        if (_underFlowers.TryGetValue((record, flower), out var mob) && mob is GardenMob { IsHeld: true } hidden) hidden.Wake();
    }

    /// <summary>Lets the record's mobs fade away, without loot: its garden was conquered.</summary>
    internal void Abandon(GardenRecord record)
    {
        foreach (var ((owner, _), posts) in _posts)
        {
            if (owner != record) continue;
            foreach (var post in posts) post.Mob?.BeginDying();
        }
        foreach (var ((owner, _), thornling) in _underFlowers)
            if (owner == record) thornling.BeginDying();
    }

    /// <summary>The beaten posts of the record's unfinished rooms for the save, each as (room, post); null for none.</summary>
    internal int[][]? Capture(GardenRecord record)
    {
        List<int[]>? beaten = null;
        foreach (var ((owner, room), posts) in _posts)
        {
            if (owner != record || record.Progress.IsFinished(room)) continue;
            Muster(posts);
            for (var i = 0; i < posts.Length; i++)
                if (posts[i].Beaten) (beaten ??= []).Add([room, i]);
        }
        return beaten?.ToArray();
    }

    /// <summary>Puts back what <see cref="Capture"/> took; an entry naming no post of the garden is dropped.</summary>
    internal void Restore(GardenRecord record, int[][]? beaten)
    {
        foreach (var entry in beaten ?? [])
        {
            if (entry is not [var room, var post] || (uint)room >= (uint)record.Site.Layout.Spaces.Count) continue;
            var posts = PostsOf(record, record.Site.Layout.Spaces[room]);
            if ((uint)post < (uint)posts.Length) posts[post].Beaten = true;
        }
    }

    private Post[] PostsOf(GardenRecord record, GardenSpace room)
    {
        if (!_posts.TryGetValue((record, room.Index), out var posts))
            _posts[(record, room.Index)] = posts =
                Array.ConvertAll(GardenGarrison.MobsOf(record.Site, room), kind => new Post(kind));
        return posts;
    }

    // Forgets the mobs that are gone: beaten ones for good, those let go for distance until somebody is near again
    private static void Muster(Post[] posts)
    {
        foreach (var post in posts)
        {
            if (post.Mob is not { } mob || (!mob.IsDead && !mob.IsDying)) continue;
            post.Beaten = mob.IsDead;
            post.Mob = null;
        }
    }

    private void Fill(GardenSite site, GardenSpace room, Post[] posts, IReadOnlyList<IMobTarget> targets)
    {
        _taken.Clear();
        for (var i = 0; i < targets.Count; i++)
            _taken.Add(targets[i].Eye - new Vector3(0f, Player.Camera.EyeHeight, 0f));
        foreach (var post in posts)
            if (post.Mob is { } mob) _taken.Add(mob.Position);
        foreach (var post in posts)
        {
            if (post.Beaten || post.Mob != null) continue;
            var feet = GardenSpots.Pick(site, room, _taken, GardenPlayConfig.GarrisonGapBlocks);
            post.Mob = SpawnMob!(post.Kind, feet);
            if (post.Mob == null) continue;
            post.Mob.WanderAnchor = GardenSpots.MiddleOf(site, room);
            _taken.Add(feet);
        }
    }

    // Whether a living player is on the room's floor within reach of it
    private static bool IsAnyoneNear(GardenSite site, GardenSpace room, IReadOnlyList<IMobTarget> targets)
    {
        var area = room.Box.Grown(GardenPlayConfig.GarrisonNearBlocks);
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].IsDead) continue;
            var (x, y, z) = targets[i].Eye.BlockCell();
            var (u, v) = site.ToLocal(x, z);
            if (y > room.FloorY && y <= room.CeilingY + 1 && area.Holds(u, v)) return true;
        }
        return false;
    }
}
