using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Silk.NET.OpenGL;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Shader and program objects, and uniforms.</summary>
internal static unsafe class ProgramCalls
{
    private static VulkanBackend Vk => EntryPointTable.Backend;

    [UnmanagedCallersOnly] private static uint CreateShader(GLEnum type) => Vk.Programs.CreateShader((ShaderType)type);
    [UnmanagedCallersOnly] private static void DeleteShader(uint shader) => Vk.Programs.DeleteShader(shader);

    [UnmanagedCallersOnly]
    private static void ShaderSource(uint shader, int count, byte** strings, int* lengths)
    {
        if (Vk.Programs.Shader(shader) is not { } target) return;
        var source = new StringBuilder();
        for (var i = 0; i < count; i++)
            source.Append(lengths == null || lengths[i] < 0 ? Marshal.PtrToStringUTF8((nint)strings[i]) : Encoding.UTF8.GetString(strings[i], lengths[i]));
        target.Source = source.ToString();
    }

    // Compiled by the link, which needs both stages to match their uniforms and varyings; an error shows in its log
    [UnmanagedCallersOnly] private static void CompileShader(uint shader) { }

    [UnmanagedCallersOnly]
    private static void GetShaderiv(uint shader, GLEnum name, int* value) => *value = name == GLEnum.CompileStatus ? 1 : 0;

    [UnmanagedCallersOnly]
    private static void GetShaderInfoLog(uint shader, int size, int* length, byte* log) => WriteLog("", size, length, log);

    [UnmanagedCallersOnly] private static uint CreateProgram() => Vk.Programs.CreateProgram();
    [UnmanagedCallersOnly] private static void AttachShader(uint program, uint shader) => Vk.Programs.Attach(program, shader);
    [UnmanagedCallersOnly] private static void DetachShader(uint program, uint shader) => Vk.Programs.Detach(program, shader);

    [UnmanagedCallersOnly]
    private static void LinkProgram(uint program)
    {
        Vk.Programs.LinkProgram(program);
        if (Vk.Programs.Find(program) is { IsCompute: false } linked) Vk.Pipelines.Warm(linked);
    }

    [UnmanagedCallersOnly]
    private static void GetProgramiv(uint program, GLEnum name, int* value) => *value = name switch
    {
        GLEnum.LinkStatus => Vk.Programs.Find(program) != null ? 1 : 0,
        GLEnum.InfoLogLength => Encoding.UTF8.GetByteCount(Vk.Programs.LogOf(program)) + 1,
        _ => throw new VulkanException($"glGetProgramiv({name}) is not implemented"),
    };

    [UnmanagedCallersOnly]
    private static void GetProgramInfoLog(uint program, int size, int* length, byte* log) => WriteLog(Vk.Programs.LogOf(program), size, length, log);

    private static void WriteLog(string text, int size, int* length, byte* log)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var written = Math.Max(0, Math.Min(bytes.Length, size - 1));
        bytes.AsSpan(0, written).CopyTo(new Span<byte>(log, written));
        if (size > 0) log[written] = 0;
        if (length != null) *length = written;
    }

    [UnmanagedCallersOnly]
    private static void DeleteProgram(uint program)
    {
        if (Vk.Programs.Find(program) is { } linked)
        {
            if (Vk.Recorder.Program == linked) Vk.Recorder.Program = null;
            Vk.Pipelines.Forget(linked.Id, Vk.Stream);
        }
        Vk.Programs.Delete(program);
    }

    [UnmanagedCallersOnly] private static void UseProgram(uint program) => Vk.Recorder.Program = Vk.Programs.Find(program);

    [UnmanagedCallersOnly]
    private static int GetUniformLocation(uint program, byte* name) =>
        Vk.Programs.Find(program)?.LocationOf(Marshal.PtrToStringUTF8((nint)name) ?? "") ?? -1;

    [UnmanagedCallersOnly] private static void Uniform1i(int location, int x) => Vk.Recorder.Program?.Set(location, x);
    [UnmanagedCallersOnly] private static void Uniform1f(int location, float x) => Vk.Recorder.Program?.Set(location, x);
    [UnmanagedCallersOnly] private static void Uniform2i(int location, int x, int y) => Vk.Recorder.Program?.Set(location, (x, y));
    [UnmanagedCallersOnly] private static void Uniform2f(int location, float x, float y) => Vk.Recorder.Program?.Set(location, new Vector2(x, y));
    [UnmanagedCallersOnly] private static void Uniform3f(int location, float x, float y, float z) => Vk.Recorder.Program?.Set(location, new Vector3(x, y, z));

    [UnmanagedCallersOnly]
    private static void Uniform4f(int location, float x, float y, float z, float w) => Vk.Recorder.Program?.Set(location, new Vector4(x, y, z, w));

    [UnmanagedCallersOnly]
    private static void UniformMatrix4fv(int location, int count, byte transpose, float* values)
    {
        if (count != 1) throw new VulkanException("glUniformMatrix4fv sets one matrix at a time");
        Vk.Recorder.Program?.SetMatrix(location, values, transpose != 0);
    }
}
