namespace Jus.Gpu;

/// <summary>A drawing program as a SPIR-V 1.0 module for Vulkan (entry "main"): the 32 parameters are push constants, set 0 binding 0 is
/// the data, binding 1 the layers. The numbers are those of the SPIR-V specification.</summary>
public static class Spirv
{
    private const uint PushConstant = 9, Input = 1, Uniform = 2;

    public static uint[] Write(Kernel k)
    {
        uint id = 0;
        uint New() => ++id;
        List<uint> head = [], types = [], code = [];
        void Emit(List<uint> to, uint op, params ReadOnlySpan<uint> words)
        {
            to.Add((uint)(words.Length + 1) << 16 | op);
            foreach (uint w in words) to.Add(w);
        }

        uint main = New(), gid = New(), data = New(), layers = New(), parameters = New();
        uint tVoid = New(), tMain = New(), tBool = New(), tInt = New(), tUint = New(), tId = New(), tpId = New(), tpInt = New(), tpParam = New();
        uint tWords = New(), tBuffer = New(), tpBuffer = New(), length = New(), tParams = New(), tPush = New(), tpPush = New();
        Emit(head, 17, 1);                                                    // OpCapability Shader
        Emit(head, 14, 0, 1);                                                 // OpMemoryModel Logical GLSL450
        Emit(head, 15, 5, main, 'm' | 'a' << 8 | 'i' << 16 | 'n' << 24, 0, gid);   // OpEntryPoint GLCompute "main"
        Emit(head, 16, main, 17, Kernel.Group, Kernel.Group, 1);              // OpExecutionMode LocalSize
        Emit(head, 71, gid, 11, 28);                                          // OpDecorate BuiltIn GlobalInvocationId
        Emit(head, 71, tWords, 6, 4);                                         // ArrayStride
        Emit(head, 72, tBuffer, 0, 35, 0);                                    // OpMemberDecorate Offset
        Emit(head, 71, tBuffer, 3);                                           // BufferBlock
        Emit(head, 71, data, 34, 0);                                          // DescriptorSet, Binding
        Emit(head, 71, data, 33, 0);
        Emit(head, 71, layers, 34, 0);
        Emit(head, 71, layers, 33, 1);
        Emit(head, 71, tParams, 6, 4);
        Emit(head, 72, tPush, 0, 35, 0);
        Emit(head, 71, tPush, 2);                                             // Block

        Emit(types, 19, tVoid);
        Emit(types, 33, tMain, tVoid);
        Emit(types, 20, tBool);
        Emit(types, 21, tInt, 32, 1);
        Emit(types, 21, tUint, 32, 0);
        Emit(types, 23, tId, tUint, 3);
        Emit(types, 32, tpId, Input, tId);
        Emit(types, 32, tpInt, Uniform, tInt);
        Emit(types, 32, tpParam, PushConstant, tInt);
        Emit(types, 43, tUint, length, Kernel.Parameters);
        Emit(types, 29, tWords, tInt);
        Emit(types, 30, tBuffer, tWords);
        Emit(types, 32, tpBuffer, Uniform, tBuffer);
        Emit(types, 28, tParams, tInt, length);
        Emit(types, 30, tPush, tParams);
        Emit(types, 32, tpPush, PushConstant, tPush);
        Emit(types, 59, tpId, gid, Input);
        Emit(types, 59, tpBuffer, data, Uniform);
        Emit(types, 59, tpBuffer, layers, Uniform);
        Emit(types, 59, tpPush, parameters, PushConstant);
        var constants = new Dictionary<int, uint>();
        uint Const(int v)
        {
            if (constants.TryGetValue(v, out uint c)) return c;
            Emit(types, 43, tInt, c = New(), unchecked((uint)v));
            return constants[v] = c;
        }

        Emit(code, 54, tVoid, main, 0, tMain);                                // OpFunction
        Emit(code, 248, New());                                               // OpLabel
        uint invocation = New();
        Emit(code, 61, tId, invocation, gid);
        var made = new Dictionary<Node, uint>();
        uint Address(uint pointer, uint variable, uint index)
        {
            uint at = New();
            Emit(code, 65, pointer, at, variable, Const(0), index);           // OpAccessChain
            return at;
        }
        foreach (var n in Node.Order(k.When, k.Value, k.Place))
        {
            if (n.Op == Op.Const) { made[n] = Const(n.Value); continue; }
            uint a = n.A is null ? 0 : made[n.A], b = n.B is null ? 0 : made[n.B], c = n.C is null ? 0 : made[n.C];
            uint r;
            switch (n.Op)
            {
                case Op.X or Op.Y:
                    uint part = New();
                    Emit(code, 81, tUint, part, invocation, n.Op == Op.X ? 0u : 1u);
                    Emit(code, 124, tInt, r = New(), part);                   // OpBitcast
                    break;
                case Op.Param or Op.Data or Op.Pixel:
                    uint at = n.Op == Op.Param ? Address(tpParam, parameters, Const(n.Value)) : Address(tpInt, n.Op == Op.Data ? data : layers, a);
                    Emit(code, 61, tInt, r = New(), at);
                    break;
                case Op.Not: Emit(code, 168, tBool, r = New(), a); break;
                case Op.Select: Emit(code, 169, tInt, r = New(), a, b, c); break;
                default:
                    uint op = n.Op switch
                    {
                        Op.Add => 128, Op.Sub => 130, Op.Mul => 132, Op.Rem => 138, Op.And => 199, Op.Or => 197, Op.Xor => 198,
                        Op.Shl => 196, Op.Sar => 195, Op.Shr => 194, Op.Eq => 170, Op.Ne => 171, Op.Lt => 177, Op.Le => 179,
                        Op.Both => 167, Op.Either => 166, _ => throw new InvalidOperationException(n.Op.ToString()),
                    };
                    Emit(code, op, n.IsTruth ? tBool : tInt, r = New(), a, b);
                    break;
            }
            made[n] = r;
        }
        uint write = New(), end = New();
        Emit(code, 247, end, 0);                                              // OpSelectionMerge
        Emit(code, 250, made[k.When], write, end);                            // OpBranchConditional
        Emit(code, 248, write);
        Emit(code, 62, Address(tpInt, layers, made[k.Place]), made[k.Value]); // OpStore
        Emit(code, 249, end);
        Emit(code, 248, end);
        Emit(code, 253);
        Emit(code, 56);
        return [0x07230203, 0x00010000, 0, id + 1, 0, .. head, .. types, .. code];
    }
}
