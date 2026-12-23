using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Jus.Game.Net;

/// <summary>
/// A copy of every changeable object reachable from a set of roots, restored in place. This is the port's own
/// machinery for rollback netcode (the original has no rollback; it waits for the other consoles, FUN_0208A060).
///
/// <para>Restoring writes the saved fields and array elements back into the same objects, so every reference,
/// delegate and closure stays valid. Objects created after the save simply become unreachable again.</para>
///
/// <para>The walk stops at <see cref="SnapshotPolicy.IsShared"/> types: the platform, the game shell and loaded
/// assets that no battle code writes to. Whether that list is right is checked by the rollback tests, which run
/// a battle with and without rollbacks and compare every field.</para>
/// </summary>
public sealed class ObjectSnapshot
{
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private List<object> _live = [], _oldLive = [];
    private List<object> _copies = [], _oldCopies = [];
    private readonly Stack<object> _todo = new();
    private readonly SnapshotPolicy _policy;

    public ObjectSnapshot(SnapshotPolicy policy) => _policy = policy;

    /// <summary>The number of objects held.</summary>
    public int Count => _live.Count;

    /// <summary>The live objects and their saved copies, in walk order.</summary>
    public IReadOnlyList<object> Live => _live;
    internal IReadOnlyList<object> Copies => _copies;

    /// <summary>Forget the saved state, keeping the buffers.</summary>
    public void Clear()
    {
        _seen.Clear();
        _live.Clear();
        _copies.Clear();
        _oldLive.Clear();
        _oldCopies.Clear();
        _todo.Clear();
    }

    /// <summary>Copy the state reachable from <paramref name="roots"/>.</summary>
    /// <remarks>Most objects are the same ones as in the last save of this snapshot, in the same order, so their
    /// copies are written over instead of made again.</remarks>
    public void Save(params ReadOnlySpan<object?> roots)
    {
        (_live, _oldLive) = (_oldLive, _live);
        (_copies, _oldCopies) = (_oldCopies, _copies);
        _seen.Clear();
        _live.Clear();
        _copies.Clear();
        _todo.Clear();
        int old = 0;
        foreach (var r in roots) Push(r);
        while (_todo.TryPop(out var o))
        {
            var ops = _policy.OpsFor(o.GetType());
            _live.Add(o);
            int at = FindOld(o, old);
            if (at >= 0)
            {
                old = at + 1;
                ops.CopyBack(o, _oldCopies[at]);
                _copies.Add(_oldCopies[at]);
            }
            else _copies.Add(ops.Clone(o));
            ops.Visit?.Invoke(o, this);
        }
        _oldLive.Clear();
        _oldCopies.Clear();
    }

    /// <summary>Look a few places ahead, so that a removed object does not shift everything after it.</summary>
    private int FindOld(object o, int from)
    {
        int end = Math.Min(from + 8, _oldLive.Count);
        for (int i = from; i < end; i++) if (ReferenceEquals(_oldLive[i], o)) return i;
        return -1;
    }

    /// <summary>Write the saved state back into the live objects.</summary>
    public void Restore()
    {
        for (int i = 0; i < _live.Count; i++)
        {
            var o = _live[i];
            _policy.OpsFor(o.GetType()).CopyBack(_copies[i], o);
        }
    }

    /// <summary>Queue a referenced object (called by the generated visitors).</summary>
    public void Push(object? o)
    {
        if (o is null) return;
        if (o is Delegate d) { PushDelegate(d); return; }
        if (_policy.OpsFor(o.GetType()).Skip) return;
        if (_seen.Add(o)) _todo.Push(o);
    }

    /// <summary>A delegate never changes; what it is bound to can.</summary>
    private void PushDelegate(Delegate d)
    {
        if (d.HasSingleTarget) { Push(d.Target); return; }
        foreach (var part in d.GetInvocationList()) Push(part.Target);
    }
}

/// <summary>Which types a snapshot leaves alone, and the generated copy code per type.</summary>
public sealed class SnapshotPolicy
{
    private readonly HashSet<Type> _shared;
    private readonly Type[] _sharedBases;
    private readonly Dictionary<Type, TypeOps> _ops = [];

    /// <param name="shared">Types never saved. Interfaces and base classes cover everything that derives from them.</param>
    public SnapshotPolicy(params Type[] shared)
    {
        _shared = [.. shared];
        _sharedBases = [.. shared.Where(t => t.IsInterface || !t.IsSealed)];
    }

    /// <summary>True for objects the snapshot neither copies nor looks into.</summary>
    public bool IsShared(Type t) =>
        t == typeof(string) || t.IsPrimitive || t.IsEnum || typeof(MemberInfo).IsAssignableFrom(t)
        || typeof(Assembly).IsAssignableFrom(t) || t.IsPointer || _shared.Contains(t)
        || t.IsDefined(typeof(SharedInSnapshotsAttribute), false)
        || (t.IsGenericType && _shared.Contains(t.GetGenericTypeDefinition()))
        || Array.Exists(_sharedBases, b => b.IsAssignableFrom(t));

    /// <summary>True when the field, or the property it backs, is marked <see cref="SharedInSnapshotsAttribute"/>: what it
    /// refers to is not saved (the reference itself is).</summary>
    public static bool IsSharedField(FieldInfo f)
    {
        if (f.IsDefined(typeof(SharedInSnapshotsAttribute))) return true;
        if (!f.Name.StartsWith('<')) return false;
        var name = f.Name[1..f.Name.IndexOf('>')];
        return f.DeclaringType!.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            ?.IsDefined(typeof(SharedInSnapshotsAttribute)) ?? false;
    }

    internal TypeOps OpsFor(Type t)
    {
        if (!_ops.TryGetValue(t, out var ops)) _ops[t] = ops = TypeOps.Create(t, IsShared(t));
        return ops;
    }
}

/// <summary>The copy operations of one type, generated once.</summary>
internal sealed class TypeOps
{
    public required bool Skip { get; init; }
    public required Func<object, object> Clone { get; init; }
    /// <summary>(from the copy, to the live object).</summary>
    public required Action<object, object> CopyBack { get; init; }
    public Action<object, ObjectSnapshot>? Visit { get; init; }

    private static readonly Func<object, object> ShallowClone = typeof(object)
        .GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!
        .CreateDelegate<Func<object, object>>();
    private static readonly MethodInfo PushMethod = typeof(ObjectSnapshot).GetMethod(nameof(ObjectSnapshot.Push))!;

    public static TypeOps Create(Type t, bool shared)
    {
        if (shared) return new TypeOps { Skip = true, Clone = o => o, CopyBack = (_, _) => { } };
        if (t.IsArray)
            return new TypeOps
            {
                Skip = false,
                Clone = o => ((Array)o).Clone(),
                CopyBack = (from, to) => Array.Copy((Array)from, (Array)to, ((Array)from).Length),
                Visit = HasReferences(t.GetElementType()!) ? ArrayVisitor(t) : null,
            };
        var fields = Fields(t).ToArray();
        if (fields.Length == 0) return new TypeOps { Skip = true, Clone = o => o, CopyBack = (_, _) => { } };
        var walked = fields.Where(f => HasReferences(f.FieldType) && !SnapshotPolicy.IsSharedField(f)).ToArray();
        return new TypeOps
        {
            Skip = false,
            Clone = ShallowClone,
            CopyBack = Copier(t, fields),
            Visit = walked.Length > 0 ? ObjectVisitor(t, walked) : null,
        };
    }

    /// <summary>Every instance field, the base classes' private ones included.</summary>
    internal static IEnumerable<FieldInfo> Fields(Type t)
    {
        for (Type? b = t; b is not null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType)
            foreach (var f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                yield return f;
    }

    /// <summary>Can a value of this type lead to an object worth visiting?</summary>
    private static bool HasReferences(Type t)
    {
        if (t == typeof(string) || t.IsPrimitive || t.IsEnum || t.IsPointer || t == typeof(decimal)) return false;
        return !t.IsValueType || Fields(t).Any(f => HasReferences(f.FieldType));
    }

    private static Action<object, object> Copier(Type t, FieldInfo[] fields)
    {
        var m = new DynamicMethod("copy_" + t.Name, null, [typeof(object), typeof(object)], typeof(ObjectSnapshot).Module, true);
        var il = m.GetILGenerator();
        foreach (var f in fields)
        {
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Castclass, t);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, t);
            il.Emit(OpCodes.Ldfld, f);
            il.Emit(OpCodes.Stfld, f);
        }
        il.Emit(OpCodes.Ret);
        return m.CreateDelegate<Action<object, object>>();
    }

    private static Action<object, ObjectSnapshot> ObjectVisitor(Type t, FieldInfo[] fields)
    {
        var m = new DynamicMethod("visit_" + t.Name, null, [typeof(object), typeof(ObjectSnapshot)], typeof(ObjectSnapshot).Module, true);
        var il = m.GetILGenerator();
        foreach (var f in fields)
            EmitVisit(il, f.FieldType, () =>
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, t);
                il.Emit(f.FieldType.IsValueType ? OpCodes.Ldflda : OpCodes.Ldfld, f);
            });
        il.Emit(OpCodes.Ret);
        return m.CreateDelegate<Action<object, ObjectSnapshot>>();
    }

    /// <summary><paramref name="load"/> leaves the reference, or for a struct its address, on the stack.</summary>
    private static void EmitVisit(ILGenerator il, Type t, Action load)
    {
        if (!t.IsValueType)
        {
            il.Emit(OpCodes.Ldarg_1);
            load();
            il.Emit(OpCodes.Call, PushMethod);
            return;
        }
        foreach (var f in Fields(t))
            if (HasReferences(f.FieldType))
                EmitVisit(il, f.FieldType, () =>
                {
                    load();
                    il.Emit(f.FieldType.IsValueType ? OpCodes.Ldflda : OpCodes.Ldfld, f);
                });
    }

    private static Action<object, ObjectSnapshot> ArrayVisitor(Type t)
    {
        var e = t.GetElementType()!;
        if (!e.IsValueType)
            return (o, s) => { foreach (var x in (Array)o) s.Push(x); };
        if (t.GetArrayRank() != 1) throw new NotSupportedException($"snapshot of {t}");
        var m = new DynamicMethod("visit_" + e.Name + "_array", null, [typeof(object), typeof(ObjectSnapshot)], typeof(ObjectSnapshot).Module, true);
        var il = m.GetILGenerator();
        var arr = il.DeclareLocal(t);
        var i = il.DeclareLocal(typeof(int));
        var head = il.DefineLabel();
        var test = il.DefineLabel();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Castclass, t);
        il.Emit(OpCodes.Stloc, arr);
        il.Emit(OpCodes.Br, test);
        il.MarkLabel(head);
        EmitVisit(il, e, () =>
        {
            il.Emit(OpCodes.Ldloc, arr);
            il.Emit(OpCodes.Ldloc, i);
            il.Emit(OpCodes.Ldelema, e);
        });
        il.Emit(OpCodes.Ldloc, i);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stloc, i);
        il.MarkLabel(test);
        il.Emit(OpCodes.Ldloc, i);
        il.Emit(OpCodes.Ldloc, arr);
        il.Emit(OpCodes.Ldlen);
        il.Emit(OpCodes.Conv_I4);
        il.Emit(OpCodes.Blt, head);
        il.Emit(OpCodes.Ret);
        return m.CreateDelegate<Action<object, ObjectSnapshot>>();
    }
}
