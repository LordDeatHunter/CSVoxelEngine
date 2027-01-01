using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using VoxelEngine.Settings;

namespace VoxelEngine.Platform;

/// <summary>Starts the game again, for a setting that only a new process can take.</summary>
internal static class Relaunch
{
    /// <summary>Starts a second copy of this process with the same arguments and working directory; called as the last thing
    /// before this one ends.</summary>
    internal static void Start()
    {
        if (Environment.ProcessPath is not { } program) return;
        // The first argument is the game's dll: an apphost finds it itself, `dotnet VoxelEngine.dll` must be told
        var hosted = Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(program, Environment.GetCommandLineArgs().Skip(hosted ? 0 : 1))
        {
            UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory,
        };
        // The override would win over the setting that was just picked
        info.Environment.Remove(RendererChoice.Variable);
        try
        {
            Process.Start(info)?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // The log is closed by now
            Console.Error.WriteLine($"The game could not start again ({e.Message}); start it by hand.");
        }
    }
}
