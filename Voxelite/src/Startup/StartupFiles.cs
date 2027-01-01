using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;

namespace VoxelEngine.Startup;

/// <summary>
/// Reads and decodes the files the game loads at startup on worker threads, in about the order the loaders ask for them,
/// so those (one thread, one file after the other) find them ready. <see cref="Clear"/> lets go of what none asked for.
/// </summary>
internal static class StartupFiles
{
    /// <summary>Queues the files under <paramref name="assets"/> and starts the workers.</summary>
    internal static void Begin(string assets)
    {
        var work = new List<Action>();
        Queue(ContentFiles.Texts, "*.json", "data");
        Queue(ContentFiles.Texts, "*.json", "models");
        Queue(BbmodelLoader.Ahead, "*.bbmodel", "models");
        Queue(ImageFile.Ahead, "*.png", "textures", "blocks");
        Queue(ImageFile.Ahead, "*.png", "textures", "items");
        Queue(SfxManager.Clips, "*.wav", "sfx");

        var next = -1;
        // Half the cores: the main thread and the content thread run beside them, and more workers only slowed those down
        for (var worker = Math.Clamp(Environment.ProcessorCount / 2, 2, 8); worker > 0; worker--)
        {
            new Thread(() =>
            {
                while (Interlocked.Increment(ref next) is var at && at < work.Count) work[at]();
            }) { IsBackground = true, Name = $"Files-{worker}" }.Start();
        }

        void Queue<T>(FilesAhead<T> kind, string pattern, params ReadOnlySpan<string> folder)
        {
            var root = Path.Combine([assets, .. folder]);
            // A missing folder is its loader's error to report
            if (!Directory.Exists(root)) return;
            foreach (var path in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)) work.Add(kind.Queue(path));
        }
    }

    /// <summary>Lets go of every file still queued, once the game has loaded.</summary>
    internal static void Clear()
    {
        ContentFiles.Texts.Clear();
        BbmodelLoader.Ahead.Clear();
        ImageFile.Ahead.Clear();
        SfxManager.Clips.Clear();
    }
}
