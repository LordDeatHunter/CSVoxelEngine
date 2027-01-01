using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>
/// The GL functions the backend implements, by name: every <see cref="UnmanagedCallersOnlyAttribute"/> method of the
/// classes beside this one, called <c>gl</c> plus its own name. They are plain C functions to the caller, so an exception
/// in one ends the process with its stack trace, like a crash in a driver would.
/// </summary>
internal static class EntryPointTable
{
    private static readonly Type[] Classes =
        [typeof(StateCalls), typeof(BufferCalls), typeof(TextureCalls), typeof(FramebufferCalls), typeof(ProgramCalls), typeof(DrawCalls)];

    private static readonly Dictionary<string, nint> Functions = Classes
        .SelectMany(c => c.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        .Where(m => m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>() != null)
        .ToDictionary(m => "gl" + m.Name, m => m.MethodHandle.GetFunctionPointer());

    /// <summary>What the calls act on. A C function has no instance, so it is static; there is one per process.</summary>
    internal static VulkanBackend Backend { get; set; } = null!;

    /// <summary>The names of every implemented function.</summary>
    internal static IReadOnlyCollection<string> Names => Functions.Keys;

    /// <summary>A function's address, 0 for one the backend does not have.</summary>
    internal static nint Find(string name) => Functions.GetValueOrDefault(name);
}
