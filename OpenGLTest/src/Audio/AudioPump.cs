using System.Collections.Generic;
using System.Threading;

namespace VoxelEngine.Audio;

/// <summary>
/// The one background thread that refills every live <see cref="AudioOutput"/>: each pass services all of them, then
/// sleeps <see cref="AudioConfig.OutputPollMilliseconds"/>. The thread starts with the first output and ends once the
/// last is removed. A pass runs under the same lock <see cref="Remove"/> takes, so once Remove returns the thread never
/// touches that output's source again and its owner may free it (and release the device).
/// </summary>
internal static class AudioPump
{
    private static readonly Lock Gate = new();
    private static readonly List<AudioOutput> Outputs = [];
    private static bool _running;

    /// <summary>Starts refilling <paramref name="output"/>, starting the thread if none runs.</summary>
    public static void Add(AudioOutput output)
    {
        lock (Gate)
        {
            Outputs.Add(output);
            if (_running) return;
            _running = true;
            new Thread(Run) { IsBackground = true, Name = "Audio output" }.Start();
        }
    }

    /// <summary>Stops refilling <paramref name="output"/>; waits out a pass in progress.</summary>
    public static void Remove(AudioOutput output)
    {
        lock (Gate) Outputs.Remove(output);
    }

    private static void Run()
    {
        while (true)
        {
            lock (Gate)
            {
                if (Outputs.Count == 0)
                {
                    _running = false;
                    return;
                }

                // An output whose refill failed has logged why and is dropped; the others play on.
                for (var i = Outputs.Count - 1; i >= 0; i--)
                    if (!Outputs[i].Pump())
                        Outputs.RemoveAt(i);
            }

            Thread.Sleep(AudioConfig.OutputPollMilliseconds);
        }
    }
}
