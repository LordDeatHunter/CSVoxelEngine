using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Silk.NET.Core.Native;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics.Vulkan.EntryPoints;
using Xunit;

namespace VoxelEngine.Tests.Graphics.Vulkan;

/// <summary>The GL calls the Vulkan renderer stands in for.</summary>
public sealed class EntryPointTests
{
    private static string SourceRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "OpenGLTest", "src"))) return Path.Combine(folder.FullName, "OpenGLTest", "src");
        throw new DirectoryNotFoundException("the game's sources are not above the test output");
    }

    /// <summary>A GL call added to a renderer must be added to the Vulkan backend too, or that renderer crashes on it. An
    /// overloaded name counts as served when one of its functions is: the text does not say which one a call takes.</summary>
    [Fact]
    public void EveryGlCallOfTheGameHasAVulkanCounterpart()
    {
        var functions = typeof(GL).GetMethods()
            .Select(m => (m.Name, Entry: m.GetCustomAttribute<NativeApiAttribute>()?.EntryPoint))
            .Where(m => m.Entry != null).ToLookup(m => m.Name, m => m.Entry!);
        var served = EntryPointTable.Names.ToHashSet();

        var missing = new SortedSet<string>();
        foreach (var file in Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}Vulkan{Path.DirectorySeparatorChar}")) continue;
            foreach (Match call in Regex.Matches(File.ReadAllText(file), @"\b_?gl\.(\w+)\s*[<(]", RegexOptions.IgnoreCase))
            {
                var entries = functions[call.Groups[1].Value].ToArray();
                if (entries.Length > 0 && !entries.Any(served.Contains)) missing.Add($"{Path.GetFileName(file)}: {call.Groups[1].Value}");
            }
        }
        Assert.Empty(missing);
    }
}
