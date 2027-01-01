using System;
using System.Collections.Generic;
using System.Linq;
using Silk.NET.OpenGL;
using Silk.NET.Shaderc;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>The GL shader and program objects: links a program by translating its GLSL (<see cref="GlslTranslator"/>),
/// compiling it to SPIR-V and laying out its descriptors. Main thread only.</summary>
internal sealed unsafe class VulkanPrograms : IDisposable
{
    private sealed class Link
    {
        internal readonly List<GlShader> Attached = [];
        internal GlProgram? Program;
        internal string Log = "";
    }

    private readonly VulkanDevice _device;
    private readonly CommandStream _stream;
    private readonly SpirvCompiler _compiler;
    private readonly Dictionary<uint, GlShader> _shaders = [];
    private readonly Dictionary<uint, Link> _links = [];
    private uint _nextName = 1;
    private int _nextId = 1;

    internal VulkanPrograms(VulkanDevice device, CommandStream stream, string cacheFolder)
    {
        (_device, _stream) = (device, stream);
        _compiler = new SpirvCompiler(cacheFolder);
    }

    internal uint CreateShader(ShaderType type)
    {
        _shaders[_nextName] = new GlShader(type);
        return _nextName++;
    }

    internal GlShader? Shader(uint name) => _shaders.GetValueOrDefault(name);
    internal void DeleteShader(uint name) => _shaders.Remove(name);

    internal uint CreateProgram()
    {
        _links[_nextName] = new Link();
        return _nextName++;
    }

    internal GlProgram? Find(uint name) => _links.GetValueOrDefault(name)?.Program;
    internal string LogOf(uint name) => _links.GetValueOrDefault(name)?.Log ?? "";

    internal void Attach(uint program, uint shader)
    {
        if (_links.TryGetValue(program, out var link) && _shaders.TryGetValue(shader, out var attached)) link.Attached.Add(attached);
    }

    internal void Detach(uint program, uint shader)
    {
        if (_links.TryGetValue(program, out var link) && _shaders.TryGetValue(shader, out var attached)) link.Attached.Remove(attached);
    }

    /// <summary>Builds the program; a failure is left in its log for <c>glGetProgramInfoLog</c>, as GL does.</summary>
    internal void LinkProgram(uint name)
    {
        if (!_links.TryGetValue(name, out var link)) return;
        try
        {
            link.Program = Build([.. link.Attached.OrderBy(s => s.Type == ShaderType.FragmentShader)]);
        }
        catch (Exception e) when (e is VulkanException or NotSupportedException)
        {
            link.Log = e.Message;
        }
    }

    private static ShaderKind KindOf(ShaderType type) => type switch
    {
        ShaderType.VertexShader => ShaderKind.VertexShader,
        ShaderType.FragmentShader => ShaderKind.FragmentShader,
        ShaderType.ComputeShader => ShaderKind.ComputeShader,
        _ => throw new NotSupportedException($"no Vulkan stage for {type}"),
    };

    private GlProgram Build(GlShader[] shaders)
    {
        var compute = shaders is [{ Type: ShaderType.ComputeShader }];
        var sources = shaders.Select(s => _compiler.Preprocess(s.Source, KindOf(s.Type))).ToArray();
        var translated = GlslTranslator.Translate(sources, !compute);
        var modules = shaders.Select((s, i) => CreateModule(_compiler.Compile(translated.Sources[i], KindOf(s.Type)))).ToArray();
        var set = CreateSetLayout(translated, compute);
        var layoutInfo = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 1, PSetLayouts = &set };
        VulkanException.Check(_device.Vk.CreatePipelineLayout(_device.Device, &layoutInfo, null, out var layout), "vkCreatePipelineLayout");
        return new GlProgram(_nextId++, translated)
        {
            IsCompute = compute, Hash = SpirvCompiler.HashOf(string.Join('\n', translated.Sources)), Modules = modules, SetLayout = set, Layout = layout,
            ComputePipeline = compute ? CreateCompute(modules[0], layout) : default,
        };
    }

    private ShaderModule CreateModule(byte[] words)
    {
        fixed (byte* code = words)
        {
            var info = new ShaderModuleCreateInfo { SType = StructureType.ShaderModuleCreateInfo, CodeSize = (nuint)words.Length, PCode = (uint*)code };
            VulkanException.Check(_device.Vk.CreateShaderModule(_device.Device, &info, null, out var module), "vkCreateShaderModule");
            return module;
        }
    }

    private DescriptorSetLayout CreateSetLayout(GlslProgram program, bool compute)
    {
        var stages = compute ? ShaderStageFlags.ComputeBit : ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
        var bindings = new List<DescriptorSetLayoutBinding>();
        foreach (var binding in program.StorageBindings)
            bindings.Add(new DescriptorSetLayoutBinding((uint)binding, DescriptorType.StorageBuffer, 1, stages));
        if (program.ValueBytes > 0)
            bindings.Add(new DescriptorSetLayoutBinding(GlslTranslator.ValueBinding, DescriptorType.UniformBuffer, 1, stages));
        if (program.ArrayBytes > 0)
            bindings.Add(new DescriptorSetLayoutBinding(GlslTranslator.ArrayBinding, DescriptorType.UniformBuffer, 1, stages));
        foreach (var opaque in program.Opaques)
            bindings.Add(new DescriptorSetLayoutBinding((uint)opaque.Binding,
                opaque.IsImage ? DescriptorType.StorageImage : DescriptorType.CombinedImageSampler, (uint)opaque.Count, stages));
        if (bindings.Sum(b => b.DescriptorCount) > VulkanDevice.MaxPushDescriptors)
            throw new VulkanException("the program uses more descriptors than one push may hold");

        fixed (DescriptorSetLayoutBinding* first = bindings.ToArray())
        {
            var info = new DescriptorSetLayoutCreateInfo
            {
                SType = StructureType.DescriptorSetLayoutCreateInfo, Flags = DescriptorSetLayoutCreateFlags.PushDescriptorBitKhr,
                BindingCount = (uint)bindings.Count, PBindings = first,
            };
            VulkanException.Check(_device.Vk.CreateDescriptorSetLayout(_device.Device, &info, null, out var layout), "vkCreateDescriptorSetLayout");
            return layout;
        }
    }

    private Pipeline CreateCompute(ShaderModule module, PipelineLayout layout)
    {
        fixed (byte* entry = "main\0"u8)
        {
            var info = new ComputePipelineCreateInfo
            {
                SType = StructureType.ComputePipelineCreateInfo, Layout = layout,
                Stage = new PipelineShaderStageCreateInfo
                {
                    SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.ComputeBit, Module = module, PName = entry,
                },
            };
            VulkanException.Check(_device.Vk.CreateComputePipelines(_device.Device, default, 1, &info, null, out var pipeline), "vkCreateComputePipelines");
            return pipeline;
        }
    }

    internal void Delete(uint name)
    {
        if (!_links.Remove(name, out var link) || link.Program is not { } program) return;
        _stream.Retire(() => Destroy(program));
    }

    private void Destroy(GlProgram program)
    {
        foreach (var module in program.Modules) _device.Vk.DestroyShaderModule(_device.Device, module, null);
        if (program.ComputePipeline.Handle != 0) _device.Vk.DestroyPipeline(_device.Device, program.ComputePipeline, null);
        _device.Vk.DestroyPipelineLayout(_device.Device, program.Layout, null);
        _device.Vk.DestroyDescriptorSetLayout(_device.Device, program.SetLayout, null);
    }

    public void Dispose()
    {
        foreach (var link in _links.Values)
            if (link.Program is { } program) Destroy(program);
        _compiler.Dispose();
    }
}
