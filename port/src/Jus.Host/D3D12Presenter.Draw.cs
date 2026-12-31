using System.Runtime.InteropServices;
using Jus.Gpu;

namespace Jus.Host;

/// <summary>The game's drawing with Direct3D 12: one compute shader per drawing program (<see cref="Kernels"/>), the words they read in
/// one buffer, the layers in another; the 32 parameters are root constants.</summary>
internal sealed unsafe partial class D3D12Presenter
{
    private const ulong DataBytes = GpuCanvas.DataWords * 4UL, LayerBytes = GpuCanvas.LayerWords * 4UL * GpuCanvas.MaxLayers, FinishedBytes = SrcPitch * SrcH;
    private GpuCanvas? _canvas;
    private nint _data, _dataUpload, _layers, _layerBack, _computeSig;
    private nint[] _programs = [];
    private uint* _words;

    public GpuCanvas StartDrawing(Action<GpuLayer, int, int, string, uint> text)
    {
        var parameters = stackalloc RootParameter[3];
        parameters[0] = new() { ParameterType = 1 /* constants */, Constants = Kernel.Parameters };
        parameters[1] = new() { ParameterType = 3 /* t0 */ };
        parameters[2] = new() { ParameterType = 4 /* u0 */ };
        var desc = new RootSignatureDesc { NumParameters = 3, Parameters = parameters };
        Check(D3D12SerializeRootSignature(&desc, 1, out nint blob, out nint err), "D3D12SerializeRootSignature" + BlobText(err));
        nint made;
        Check(((delegate* unmanaged<nint, uint, void*, nuint, Guid*, nint*, int>)V(_device, 16))(_device, 0, BlobPtr(blob), BlobSize(blob), Ptr(IID_ID3D12RootSignature), &made), "CreateRootSignature");
        Release(blob);
        _computeSig = made;

        _programs = new nint[Kernels.All.Length];
        // the compiler takes most of the time and works in parallel
        var code = new nint[_programs.Length];
        Parallel.For(0, code.Length, i => code[i] = Compile("main", "cs_5_0", Hlsl.Write(Kernels.All[i])));
        for (int i = 0; i < _programs.Length; i++)
        {
            var pipeline = new ComputePipelineDesc { RootSignature = _computeSig, Code = BlobPtr(code[i]), CodeSize = BlobSize(code[i]) };
            Check(((delegate* unmanaged<nint, ComputePipelineDesc*, Guid*, nint*, int>)V(_device, 11))(_device, &pipeline, Ptr(IID_ID3D12PipelineState), &made), "CreateComputePipelineState");
            _programs[i] = made;
            Release(code[i]);
        }
        _data = Buffer(1 /* default */, DataBytes, 0);
        _dataUpload = Buffer(2 /* upload */, DataBytes, 0xAC3);
        _layers = Buffer(1, LayerBytes, 0, 4 /* unordered access */);
        _layerBack = Buffer(3 /* readback */, FinishedBytes, 0x400);
        void* p;
        var range = new Range();
        Check(((delegate* unmanaged<nint, uint, Range*, void**, int>)V(_dataUpload, 8))(_dataUpload, 0, &range, &p), "Map");
        _words = (uint*)p;
        return _canvas = new GpuCanvas { Flush = Flush, Text = text };
    }

    public void PresentFinished(int[]? quadrants = null) => Show(drawn: true, quadrants is null or { Length: 3 } ? 1 : 2, quadrants, quadrants?.Length is 3 or 12);

    /// <summary>Adds what the canvas collected to the open command list. The buffers start and end in their common state.</summary>
    private void Record()
    {
        var canvas = _canvas!;
        var (frame, kept) = canvas.Upload(new Span<uint>(_words, GpuCanvas.DataWords));
        foreach (var (at, words) in (ReadOnlySpan<(int, int)>)[frame, kept])
            if (words > 0) ((delegate* unmanaged<nint, nint, ulong, nint, ulong, ulong, void>)V(_list, 15))(_list, _data, (ulong)at * 4, _dataUpload, (ulong)at * 4, (ulong)words * 4);
        if (frame.Words + kept.Words > 0) Transition(_data, 0x400 /* copy dest */, 0x40 /* shader resource */);
        ((delegate* unmanaged<nint, nint, void>)V(_list, 29))(_list, _computeSig);
        ((delegate* unmanaged<nint, uint, ulong, void>)V(_list, 39))(_list, 1, Address(_data));
        ((delegate* unmanaged<nint, uint, ulong, void>)V(_list, 41))(_list, 2, Address(_layers));
        int program = -1;
        var wait = new Barrier { Type = 2 /* unordered access */, Resource = _layers };
        fixed (int* parameters = canvas.Parameters)
        {
            int i = 0;
            foreach (var d in canvas.Draws)
            {
                if (d.Kernel != program) ((delegate* unmanaged<nint, nint, void>)V(_list, 25))(_list, _programs[program = d.Kernel]);
                if (d.Wait) ((delegate* unmanaged<nint, uint, Barrier*, void>)V(_list, 26))(_list, 1, &wait);
                ((delegate* unmanaged<nint, uint, uint, void*, uint, void>)V(_list, 35))(_list, 0, Kernel.Parameters, parameters + i++ * Kernel.Parameters, 0);
                ((delegate* unmanaged<nint, uint, uint, uint, void>)V(_list, 14))(_list, (uint)(d.Width + 7) / 8, (uint)(d.Height + 7) / 8, 1);
            }
        }
        canvas.Clear();
    }

    /// <summary>Runs what was collected without showing it.</summary>
    private void Flush() => Run(copy: false);

    private void Run(bool copy)
    {
        WaitIdle();
        Call(_alloc, 8);
        ((delegate* unmanaged<nint, nint, nint, int>)V(_list, 10))(_list, _alloc, 0);
        Record();
        if (copy)
        {
            Transition(_layers, 8, 0x800);
            ((delegate* unmanaged<nint, nint, ulong, nint, ulong, ulong, void>)V(_list, 15))(_list, _layerBack, 0, _layers, 0, FinishedBytes);
        }
        Check(Call(_list, 9), "Close");
        nint list = _list;
        ((delegate* unmanaged<nint, uint, nint*, void>)V(_queue, 10))(_queue, 1, &list);
        WaitIdle();
    }

    public uint[] ReadFinished()
    {
        Run(copy: true);
        void* p;
        var range = new Range { End = (nuint)FinishedBytes };
        Check(((delegate* unmanaged<nint, uint, Range*, void**, int>)V(_layerBack, 8))(_layerBack, 0, &range, &p), "Map");
        var pixels = new ReadOnlySpan<uint>(p, SrcW * SrcH).ToArray();
        var none = new Range();
        ((delegate* unmanaged<nint, uint, Range*, void>)V(_layerBack, 9))(_layerBack, 0, &none);
        return pixels;
    }

    private static ulong Address(nint resource) => ((delegate* unmanaged<nint, ulong>)V(resource, 11))(resource);

    [StructLayout(LayoutKind.Sequential)] private struct ComputePipelineDesc { public nint RootSignature; public void* Code; public nuint CodeSize; public uint NodeMask; public void* Cached; public nuint CachedSize; public int Flags; }
}
