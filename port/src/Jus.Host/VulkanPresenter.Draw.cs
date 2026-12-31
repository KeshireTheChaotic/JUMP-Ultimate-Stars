using System.Runtime.InteropServices;
using Jus.Gpu;

namespace Jus.Host;

/// <summary>The game's drawing with Vulkan: one compute pipeline per drawing program (<see cref="Kernels"/>, SPIR-V written by
/// <see cref="Spirv"/>), the words they read in one buffer, the layers in another; the 32 parameters are push constants.</summary>
internal sealed unsafe partial class VulkanPresenter
{
    private const long DataBytes = GpuCanvas.DataWords * 4L, LayerBytes = GpuCanvas.LayerWords * 4L * GpuCanvas.MaxLayers, FinishedBytes = W * H * 4;
    private const uint ParameterBytes = Kernel.Parameters * 4, Compute = 0x20, Transfer = 0x1000, ComputeStage = 0x800;
    private GpuCanvas? _canvas;
    private ulong _data, _dataMem, _dataStaging, _dataStagingMem, _layers, _layersMem, _setLayout, _layout, _descriptors, _set;
    private ulong[] _programs = [];
    private uint* _words;

    public GpuCanvas StartDrawing(Action<GpuLayer, int, int, string, uint> text)
    {
        // one set: storage buffers 0 (data) and 1 (layers)
        var bindings = stackalloc VkDescriptorSetLayoutBinding[2];
        for (uint i = 0; i < 2; i++) bindings[i] = new() { binding = i, descriptorType = 7, descriptorCount = 1, stageFlags = Compute };
        var slci = new VkDescriptorSetLayoutCreateInfo { sType = 32, bindingCount = 2, pBindings = bindings };
        Check(vkCreateDescriptorSetLayout(_device, &slci, null, out _setLayout), "vkCreateDescriptorSetLayout");
        ulong setLayout = _setLayout;
        var push = new VkPushConstantRange { stageFlags = Compute, size = ParameterBytes };
        var plci = new VkPipelineLayoutCreateInfo { sType = 30, setLayoutCount = 1, pSetLayouts = &setLayout, pushConstantRangeCount = 1, pPushConstantRanges = &push };
        Check(vkCreatePipelineLayout(_device, &plci, null, out _layout), "vkCreatePipelineLayout");

        _programs = new ulong[Kernels.All.Length];
        using (var main = new Utf8("main"))
            for (int i = 0; i < _programs.Length; i++)
            {
                uint[] code = Spirv.Write(Kernels.All[i]);
                ulong module, pipeline;
                fixed (uint* pc = code)
                {
                    var smci = new VkShaderModuleCreateInfo { sType = 16, codeSize = (nuint)code.Length * 4, pCode = pc };
                    Check(vkCreateShaderModule(_device, &smci, null, out module), "vkCreateShaderModule");
                }
                var cpci = new VkComputePipelineCreateInfo
                {
                    sType = 29, stage = new() { sType = 18, stage = Compute, module = module, pName = main.Ptr }, layout = _layout, basePipelineIndex = -1,
                };
                int r = vkCreateComputePipelines(_device, 0, 1, &cpci, null, &pipeline);
                vkDestroyShaderModule(_device, module, null);
                Check(r, $"vkCreateComputePipelines ({Kernels.All[i].Name})");
                _programs[i] = pipeline;
            }

        (_dataStaging, _dataStagingMem, nint words) = HostBuffer(DataBytes);
        _words = (uint*)words;
        (_data, _dataMem) = Buffer(DataBytes, 0x2 | 0x20 /* transfer dst, storage */, 0x1);
        (_layers, _layersMem) = Buffer(LayerBytes, 0x1 | 0x20 /* transfer src, storage */, 0x1);

        var size = new VkDescriptorPoolSize { type = 7, descriptorCount = 2 };
        var dpci = new VkDescriptorPoolCreateInfo { sType = 33, maxSets = 1, poolSizeCount = 1, pPoolSizes = &size };
        Check(vkCreateDescriptorPool(_device, &dpci, null, out _descriptors), "vkCreateDescriptorPool");
        var dsai = new VkDescriptorSetAllocateInfo { sType = 34, descriptorPool = _descriptors, descriptorSetCount = 1, pSetLayouts = &setLayout };
        ulong set;
        Check(vkAllocateDescriptorSets(_device, &dsai, &set), "vkAllocateDescriptorSets");
        _set = set;
        var buffers = stackalloc VkDescriptorBufferInfo[2] { new() { buffer = _data, range = (ulong)DataBytes }, new() { buffer = _layers, range = (ulong)LayerBytes } };
        var writes = stackalloc VkWriteDescriptorSet[2];
        for (uint i = 0; i < 2; i++) writes[i] = new() { sType = 35, dstSet = set, dstBinding = i, descriptorCount = 1, descriptorType = 7, pBufferInfo = buffers + i };
        vkUpdateDescriptorSets(_device, 2, writes, 0, null);
        return _canvas = new GpuCanvas { Flush = Flush, Text = text };
    }

    public void PresentFinished(int[]? quadrants = null) => Show(drawn: true, quadrants is null or { Length: 3 } ? 1 : 2, quadrants, quadrants?.Length is 3 or 12);

    /// <summary>Adds what the canvas collected to the open command buffer; afterwards the layers can be copied from.</summary>
    private void Record()
    {
        var canvas = _canvas!;
        var (frame, kept) = canvas.Upload(new Span<uint>(_words, GpuCanvas.DataWords));
        foreach (var (at, words) in (ReadOnlySpan<(int, int)>)[frame, kept])
        {
            if (words == 0) continue;
            var region = new VkBufferCopy { srcOffset = (ulong)at * 4, dstOffset = (ulong)at * 4, size = (ulong)words * 4 };
            vkCmdCopyBuffer(_cmd, _dataStaging, _data, 1, &region);
        }
        Wait(Transfer, 0x1000 /* transfer write */, ComputeStage, 0x20 /* shader read */);
        ulong set = _set;
        vkCmdBindDescriptorSets(_cmd, 1 /* compute */, _layout, 0, 1, &set, 0, null);
        int program = -1, i = 0;
        fixed (int* parameters = canvas.Parameters)
            foreach (var d in canvas.Draws)
            {
                if (d.Kernel != program) vkCmdBindPipeline(_cmd, 1, _programs[program = d.Kernel]);
                if (d.Wait) Wait(ComputeStage, 0x40 /* shader write */, ComputeStage, 0x20 | 0x40);
                vkCmdPushConstants(_cmd, _layout, Compute, 0, ParameterBytes, parameters + i++ * Kernel.Parameters);
                vkCmdDispatch(_cmd, (uint)(d.Width + 7) / 8, (uint)(d.Height + 7) / 8, 1);
            }
        Wait(ComputeStage, 0x40, Transfer | ComputeStage, 0x800 /* transfer read */ | 0x20 | 0x40);
        canvas.Clear();
    }

    private void Wait(uint fromStage, uint fromAccess, uint toStage, uint toAccess)
    {
        var b = new VkMemoryBarrier { sType = 46, srcAccessMask = fromAccess, dstAccessMask = toAccess };
        vkCmdPipelineBarrier(_cmd, fromStage, toStage, 0, 1, &b, 0, null, 0, null);
    }

    /// <summary>Runs what was collected without showing it.</summary>
    private void Flush() => Run(copy: false);

    private void Run(bool copy)
    {
        ulong fence = _fence;
        vkWaitForFences(_device, 1, &fence, 1, ulong.MaxValue);
        vkResetCommandBuffer(_cmd, 0);
        var begin = new VkCommandBufferBeginInfo { sType = 42, flags = 1 };
        vkBeginCommandBuffer(_cmd, &begin);
        Record();
        if (copy)
        {
            var region = new VkBufferCopy { size = (ulong)FinishedBytes };
            vkCmdCopyBuffer(_cmd, _layers, _readback, 1, &region);
            Wait(Transfer, 0x1000, 0x4000 /* host */, 0x2000 /* host read */);
        }
        vkEndCommandBuffer(_cmd);
        nint cmd = _cmd;
        var submit = new VkSubmitInfo { sType = 4, commandBufferCount = 1, pCommandBuffers = &cmd };
        vkResetFences(_device, 1, &fence);
        Check(vkQueueSubmit(_queue, 1, &submit, _fence), "vkQueueSubmit");
        Check(vkWaitForFences(_device, 1, &fence, 1, ulong.MaxValue), "vkWaitForFences");
    }

    public uint[] ReadFinished()
    {
        Run(copy: true);
        return new ReadOnlySpan<uint>(_readbackMapped, W * H).ToArray();
    }

    private void StopDrawing()
    {
        foreach (ulong p in _programs) vkDestroyPipeline(_device, p, null);
        vkDestroyDescriptorPool(_device, _descriptors, null);
        vkDestroyPipelineLayout(_device, _layout, null);
        vkDestroyDescriptorSetLayout(_device, _setLayout, null);
        foreach (ulong b in new[] { _data, _dataStaging, _layers }) vkDestroyBuffer(_device, b, null);
        foreach (ulong m in new[] { _dataMem, _dataStagingMem, _layersMem }) vkFreeMemory(_device, m, null);
    }

    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorSetLayoutBinding { public uint binding; public int descriptorType; public uint descriptorCount, stageFlags; public ulong* pImmutableSamplers; }
    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorSetLayoutCreateInfo { public int sType; public void* pNext; public uint flags, bindingCount; public VkDescriptorSetLayoutBinding* pBindings; }
    [StructLayout(LayoutKind.Sequential)] private struct VkPushConstantRange { public uint stageFlags, offset, size; }
    [StructLayout(LayoutKind.Sequential)] private struct VkPipelineLayoutCreateInfo { public int sType; public void* pNext; public uint flags, setLayoutCount; public ulong* pSetLayouts; public uint pushConstantRangeCount; public VkPushConstantRange* pPushConstantRanges; }
    [StructLayout(LayoutKind.Sequential)] private struct VkShaderModuleCreateInfo { public int sType; public void* pNext; public uint flags; public nuint codeSize; public uint* pCode; }
    [StructLayout(LayoutKind.Sequential)] private struct VkPipelineShaderStageCreateInfo { public int sType; public void* pNext; public uint flags, stage; public ulong module; public byte* pName; public void* pSpecializationInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct VkComputePipelineCreateInfo { public int sType; public void* pNext; public uint flags; public VkPipelineShaderStageCreateInfo stage; public ulong layout, basePipelineHandle; public int basePipelineIndex; }
    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorPoolSize { public int type; public uint descriptorCount; }
    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorPoolCreateInfo { public int sType; public void* pNext; public uint flags, maxSets, poolSizeCount; public VkDescriptorPoolSize* pPoolSizes; }
    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorSetAllocateInfo { public int sType; public void* pNext; public ulong descriptorPool; public uint descriptorSetCount; public ulong* pSetLayouts; }
    [StructLayout(LayoutKind.Sequential)] private struct VkDescriptorBufferInfo { public ulong buffer, offset, range; }
    [StructLayout(LayoutKind.Sequential)] private struct VkWriteDescriptorSet { public int sType; public void* pNext; public ulong dstSet; public uint dstBinding, dstArrayElement, descriptorCount; public int descriptorType; public void* pImageInfo; public VkDescriptorBufferInfo* pBufferInfo; public void* pTexelBufferView; }
    [StructLayout(LayoutKind.Sequential)] private struct VkMemoryBarrier { public int sType; public void* pNext; public uint srcAccessMask, dstAccessMask; }
    [StructLayout(LayoutKind.Sequential)] private struct VkBufferCopy { public ulong srcOffset, dstOffset, size; }

    [DllImport(Lib)] private static extern int vkCreateDescriptorSetLayout(nint device, VkDescriptorSetLayoutCreateInfo* ci, void* alloc, out ulong layout);
    [DllImport(Lib)] private static extern void vkDestroyDescriptorSetLayout(nint device, ulong layout, void* alloc);
    [DllImport(Lib)] private static extern int vkCreatePipelineLayout(nint device, VkPipelineLayoutCreateInfo* ci, void* alloc, out ulong layout);
    [DllImport(Lib)] private static extern void vkDestroyPipelineLayout(nint device, ulong layout, void* alloc);
    [DllImport(Lib)] private static extern int vkCreateShaderModule(nint device, VkShaderModuleCreateInfo* ci, void* alloc, out ulong module);
    [DllImport(Lib)] private static extern void vkDestroyShaderModule(nint device, ulong module, void* alloc);
    [DllImport(Lib)] private static extern int vkCreateComputePipelines(nint device, ulong cache, uint count, VkComputePipelineCreateInfo* ci, void* alloc, ulong* pipelines);
    [DllImport(Lib)] private static extern void vkDestroyPipeline(nint device, ulong pipeline, void* alloc);
    [DllImport(Lib)] private static extern int vkCreateDescriptorPool(nint device, VkDescriptorPoolCreateInfo* ci, void* alloc, out ulong pool);
    [DllImport(Lib)] private static extern void vkDestroyDescriptorPool(nint device, ulong pool, void* alloc);
    [DllImport(Lib)] private static extern int vkAllocateDescriptorSets(nint device, VkDescriptorSetAllocateInfo* ai, ulong* sets);
    [DllImport(Lib)] private static extern void vkUpdateDescriptorSets(nint device, uint writes, VkWriteDescriptorSet* pWrites, uint copies, void* pCopies);
    [DllImport(Lib)] private static extern void vkCmdBindPipeline(nint cmd, int bindPoint, ulong pipeline);
    [DllImport(Lib)] private static extern void vkCmdBindDescriptorSets(nint cmd, int bindPoint, ulong layout, uint first, uint count, ulong* sets, uint dynamicCount, uint* dynamicOffsets);
    [DllImport(Lib)] private static extern void vkCmdPushConstants(nint cmd, ulong layout, uint stages, uint offset, uint size, void* values);
    [DllImport(Lib)] private static extern void vkCmdDispatch(nint cmd, uint x, uint y, uint z);
    [DllImport(Lib)] private static extern void vkCmdCopyBuffer(nint cmd, ulong src, ulong dst, uint count, VkBufferCopy* regions);
}
