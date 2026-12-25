using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Silk.NET.Shaderc;

namespace VoxelEngine.Graphics.Vulkan.Shaders;

/// <summary>
/// GLSL to SPIR-V through shaderc, keeping every result on disk under a hash of its source: the big world shader takes far
/// longer to compile than to read back, and every launch would pay for it again. Main thread only.
/// </summary>
internal sealed unsafe class SpirvCompiler : IDisposable
{
    // Part of every hash; a change to how sources are compiled gives it a new value, and old files go unread
    private const string CacheVersion = "spirv-1";

    private readonly Shaderc _shaderc = Shaderc.GetApi();
    private readonly Compiler* _compiler;
    private readonly CompileOptions* _options;
    private readonly string _folder;

    internal SpirvCompiler(string folder)
    {
        _folder = folder;
        _compiler = _shaderc.CompilerInitialize();
        _options = _shaderc.CompileOptionsInitialize();
        // 1.3 is (1 << 22 | 3 << 12); shaderc takes Vulkan's own version numbers
        _shaderc.CompileOptionsSetTargetEnv(_options, TargetEnv.Vulkan, (1u << 22) | (3u << 12));
        _shaderc.CompileOptionsSetOptimizationLevel(_options, OptimizationLevel.Performance);
        _shaderc.CompileOptionsSetSuppressWarnings(_options);
    }

    /// <summary>The source with its conditionals, macros and comments resolved.</summary>
    internal string Preprocess(string source, ShaderKind kind) =>
        Encoding.UTF8.GetString(Cached("pre", source, kind, preprocess: true));

    /// <summary>The SPIR-V words of a translated source.</summary>
    internal byte[] Compile(string source, ShaderKind kind) => Cached("spv", source, kind, preprocess: false);

    private byte[] Cached(string extension, string source, ShaderKind kind, bool preprocess)
    {
        var hash = HashOf($"{CacheVersion}\n{kind}\n{source}");
        var path = Path.Combine(_folder, $"{hash}.{extension}");
        try
        {
            if (File.Exists(path) && File.ReadAllBytes(path) is { Length: > 0 } cached) return cached;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Unreadable: compile it as if it were missing
        }

        var bytes = Run(source, kind, preprocess);
        try
        {
            // Written aside and moved, so a game closed halfway leaves no torn file behind
            var partial = $"{path}.{Environment.ProcessId}";
            File.WriteAllBytes(partial, bytes);
            File.Move(partial, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Vulkan shader cache not written ({e.Message})");
        }
        return bytes;
    }

    internal static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];

    private byte[] Run(string source, ShaderKind kind, bool preprocess)
    {
        var text = Encoding.UTF8.GetBytes(source);
        fixed (byte* start = text)
        fixed (byte* file = "shader\0"u8)
        fixed (byte* entry = "main\0"u8)
        {
            var result = preprocess
                ? _shaderc.CompileIntoPreprocessedText(_compiler, start, (nuint)text.Length, kind, file, entry, _options)
                : _shaderc.CompileIntoSpv(_compiler, start, (nuint)text.Length, kind, file, entry, _options);
            try
            {
                if (_shaderc.ResultGetCompilationStatus(result) != CompilationStatus.Success)
                    throw new VulkanException(Marshal.PtrToStringUTF8((nint)_shaderc.ResultGetErrorMessage(result)) ?? "shader compilation failed");
                return new ReadOnlySpan<byte>(_shaderc.ResultGetBytes(result), (int)_shaderc.ResultGetLength(result)).ToArray();
            }
            finally
            {
                _shaderc.ResultRelease(result);
            }
        }
    }

    public void Dispose()
    {
        _shaderc.CompileOptionsRelease(_options);
        _shaderc.CompilerRelease(_compiler);
    }
}
