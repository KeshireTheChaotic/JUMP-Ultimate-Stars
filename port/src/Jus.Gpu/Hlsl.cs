using System.Text;

namespace Jus.Gpu;

/// <summary>A drawing program as an HLSL compute shader (cs_5_0, entry "main"): b0 the 32 parameters, t0 the data, u0 the layers.</summary>
public static class Hlsl
{
    public static string Write(Kernel k)
    {
        var s = new StringBuilder($$"""
            cbuffer Parameters : register(b0) { int4 p[{{Kernel.Parameters / 4}}]; }
            StructuredBuffer<int> data : register(t0);
            RWStructuredBuffer<int> layers : register(u0);
            [numthreads({{Kernel.Group}}, {{Kernel.Group}}, 1)]
            void main(uint3 id : SV_DispatchThreadID)
            {

            """);
        foreach (var n in Node.Order(k.When, k.Value, k.Place))
        {
            string a = $"v{n.A?.Id}", b = $"v{n.B?.Id}", c = $"v{n.C?.Id}";
            string e = n.Op switch
            {
                Op.Const => $"asint({unchecked((uint)n.Value)}u)", Op.Param => $"p[{n.Value / 4}][{n.Value % 4}]", Op.X => "int(id.x)", Op.Y => "int(id.y)",
                Op.Data => $"data[{a}]", Op.Pixel => $"layers[{a}]",
                Op.Add => $"{a} + {b}", Op.Sub => $"{a} - {b}", Op.Mul => $"{a} * {b}", Op.Rem => $"{a} % {b}",
                Op.And => $"{a} & {b}", Op.Or => $"{a} | {b}", Op.Xor => $"{a} ^ {b}",
                Op.Shl => $"{a} << {b}", Op.Sar => $"{a} >> {b}", Op.Shr => $"asint(asuint({a}) >> {b})",
                Op.Eq => $"{a} == {b}", Op.Ne => $"{a} != {b}", Op.Lt => $"{a} < {b}", Op.Le => $"{a} <= {b}",
                Op.Both => $"{a} && {b}", Op.Either => $"{a} || {b}", Op.Not => $"!{a}", Op.Select => $"{a} ? {b} : {c}",
                _ => throw new InvalidOperationException(n.Op.ToString()),
            };
            s.Append($"    {(n.IsTruth ? "bool" : "int")} v{n.Id} = {e};\n");
        }
        s.Append($"    if (v{k.When.Id}) layers[v{k.Place.Id}] = v{k.Value.Id};\n}}\n");
        return s.ToString();
    }
}
