using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov05;

/// <summary>JPowerData (JPowerData_Create 0x021652E8): bin/jpower.bin read as is, 0x130 bytes per tree: s32 root koma
/// id (FUN_02165398), then 5 columns × 3 rows of 0x14-byte nodes at +4 + column·0x3C + row·0x14 (FUN_021653AC):
/// +0 link (route shape and predecessor row offset), +1 required ability, +2 kind, +4 u16 target, +8 6 × u16 cost.
/// The original indexes the file without bounds checks; where the port would read outside it, it halts the game
/// (<see cref="JusGame.Halt"/>), standing in for the original reading whatever follows the buffer.</summary>
public sealed class JPowerTreeData
{
    public const int TreeSize = 0x130, NodeSize = 0x14;

    /// <summary>A node as FUN_021653AC addresses it.</summary>
    public sealed record Node(int Tree, int Column, int Row, int Link, int RequiredAbility, int Kind, int Target, int[] Cost)
    {
        /// <summary>The node widget's +0x124: column·3 + row.</summary>
        public int Index => Column * 3 + Row;
    }

    private readonly JusGame _game;
    private readonly byte[] _data, _demo;
    private readonly KomaTable _koma;

    /// <summary>JPower work +0x108 = FUN_0214E690(): the number of koma.bin records with kind (+6) 2; FUN_021649CC
    /// searches that many trees.</summary>
    public int SearchCount { get; }
    /// <summary>The trees the file holds (the original has no such count; for tests and range checks).</summary>
    public int TreeCount => _data.Length / TreeSize;

    public JPowerTreeData(JusGame game)
    {
        _game = game;
        var a = game.Platform.Assets;
        _data = a.Read("bin/jpower.bin");
        _demo = a.Read("bin/demo.bin");                                     // DemoData_Create 0x0216D3C8: data = file + 4
        _koma = KomaTable.Load(a);
        SearchCount = _koma.Records.Count(k => k.Kind == 2);
    }

    private bool InFile(int offset, int size, string what)
    {
        if (offset >= 0 && offset + size <= _data.Length) return true;
        _game.Halt($"J Power: {what} at jpower.bin +0x{offset:X} is outside the file (0x{_data.Length:X} bytes)");
        return false;
    }

    /// <summary>FUN_02165398(data, tree): the tree's root koma id, or null after a halt.</summary>
    public int? RootKoma(int tree)
    {
        int o = tree * TreeSize;
        return InFile(o, 4, $"tree {tree} root") ? BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(o)) : null;
    }

    /// <summary>FUN_021653AC(data, tree, column, row), or null after a halt.</summary>
    public Node? NodeAt(int tree, int column, int row)
    {
        int p = tree * TreeSize + 4 + column * 0x3C + row * NodeSize;
        if (!InFile(p, NodeSize, $"tree {tree} node ({column}, {row})")) return null;
        var cost = new int[6];
        for (int i = 0; i < 6; i++) cost[i] = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(p + 8 + 2 * i));
        return new Node(tree, column, row, _data[p], _data[p + 1], _data[p + 2],
            BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(p + 4)), cost);
    }

    private SaveWork Save => _game.Globals.Save;
    private bool Bit(int offset, int n) => (BinaryPrimitives.ReadUInt32LittleEndian(Save.Image.Data.AsSpan(offset + (n >> 5) * 4)) & (1u << (n & 31))) != 0;

    /// <summary>FUN_02164234: the node's item is already owned, by kind: 1 koma (+0x8F4), 2 +0xA74, 3 +0xA7C,
    /// 4 +0x9DC, 5 +0x8EC bit target+1, 6 +0x9EC, 7 +0xA68 bit target+1, 8 +0xA24, 9 +0xA40, 10 +0xA58,
    /// 11 +0xA70; kind 0 and others: not owned.</summary>
    public bool Owned(Node n) => n.Kind switch
    {
        1 => Save.KomaOwned(n.Target),
        2 => Bit(0xA74, n.Target),
        3 => Bit(0xA7C, n.Target),
        4 => Bit(0x9DC, n.Target),
        5 => Bit(0x8EC, n.Target + 1),
        6 => Bit(0x9EC, n.Target),
        7 => Bit(0xA68, n.Target + 1),
        8 => Bit(0xA24, n.Target),
        9 => Bit(0xA40, n.Target),
        10 => Bit(0xA58, n.Target),
        11 => Bit(0xA70, n.Target),
        _ => false,
    };

    /// <summary>FUN_021649CC(data, ability, count): the root koma of the first tree t &lt; <see cref="SearchCount"/>
    /// with a node whose +1 (required ability) equals <paramref name="ability"/>; 0 when none. Null after a halt
    /// (the search reaches past the file before finding one).</summary>
    public int? AbilityOwner(int ability)
    {
        for (int t = 0; t < SearchCount; t++)
        {
            int? root = RootKoma(t);
            if (root is null) return null;
            for (int c = 0; c < 5; c++)
                for (int r = 0; r < 3; r++)
                {
                    if (NodeAt(t, c, r) is not { } n) return null;
                    if (n.RequiredAbility == ability) return root;
                }
        }
        return 0;
    }

    /// <summary>FUN_0216458C(data, tree, column, row, demo, count): whether the node can be taken (otherwise the scene
    /// disables it, FUN_02164AEC). A required ability (+1 ≠ 0) must be set in save +0xA74 (FUN_02164434). By kind:
    /// 0 never; 2 the koma owning that ability (FUN_021649CC) must be owned (FUN_02164410); 7 progress flag 0x20;
    /// 8 the demo's id (s8 at demo.bin entry +0x10, FUN_0216D4F8) seen (save +0xA1C); 9 BGM target heard (+0xA34).
    /// Column 0 is then open; any other node needs the node at (column − 1, row + s8 table 0x0216D738[link]) owned
    /// (FUN_02164234), addressed linearly by FUN_021653AC like the original.</summary>
    public bool Available(Node n)
    {
        if (n.RequiredAbility != 0 && !Bit(0xA74, n.RequiredAbility)) return false;
        switch (n.Kind)
        {
            case 0: return false;
            case 2:
                if (AbilityOwner(n.Target) is not int owner) return false;
                if (!Save.KomaOwned(owner)) return false;
                break;
            case 7:
                if ((Save.ProgressFlags & 0x20) == 0) return false;
                break;
            case 8:
                int p = 4 + n.Target * 0x14 + 0x10;
                if (p >= _demo.Length) { _game.Halt($"J Power: demo {n.Target} is outside demo.bin"); return false; }
                int demo = (sbyte)_demo[p];
                if (demo < 0) { _game.Halt($"J Power: demo {n.Target} has the negative id {demo} (save +0xA1C index)"); return false; }
                if (!Save.DemoSeen(demo)) return false;
                break;
            case 9:
                if (!Save.BgmHeard(n.Target)) return false;
                break;
        }
        if (n.Column == 0) return true;
        // s8 table 0x0216D738 indexed by the link byte (the shipped data only has links 0..3)
        if (_game.Tables?.ReadOv05(0x0216D738u + (uint)n.Link, 1) is not { } b)
        {
            _game.Halt($"J Power: link {n.Link}: 0x{0x0216D738 + n.Link:X8} is not in jus/arm9tables.json (re-run `jus extract`)");
            return false;
        }
        // FUN_021653AC(data, tree, column − 1, row + offset): linear, so a row outside 0..2 lands in another column
        int pos = n.Tree * TreeSize + 4 + (n.Column - 1) * 0x3C + (n.Row + (sbyte)b[0]) * NodeSize;
        if (!InFile(pos, NodeSize, $"tree {n.Tree} predecessor of ({n.Column}, {n.Row})")) return false;
        int rel = pos - (n.Tree * TreeSize + 4);
        if (rel < 0) { _game.Halt($"J Power: tree {n.Tree} predecessor of ({n.Column}, {n.Row}) is before the tree"); return false; }
        return Owned(NodeAt(n.Tree, rel / 0x3C, rel % 0x3C / NodeSize)!);
    }

    /// <summary>FUN_02162378(data, tree, demo, count): some node of the tree is not owned and available (the J Power
    /// list's "new" mark).</summary>
    public bool HasNew(int tree)
    {
        for (int c = 0; c < 5; c++)
            for (int r = 0; r < 3; r++)
            {
                if (NodeAt(tree, c, r) is not { } n) return false;
                if (!Owned(n) && Available(n)) return true;
            }
        return false;
    }

    private int BalanceOffset => SaveImage.RecordsOffset + Save.Image.Record * SaveImage.RecordSize + 8;
    /// <summary>FUN_0207281C(slot): the J Power balance of slot 0..5 (current save record +8 + 4·slot).</summary>
    public int Balance(int slot) => BinaryPrimitives.ReadInt32LittleEndian(Save.Image.Data.AsSpan(BalanceOffset + slot * 4));
    public int[] Balances => [.. Enumerable.Range(0, 6).Select(Balance)];

    /// <summary>FUN_02164458(node, out): ok while every slot so far has balance − cost ≥ 0 (FUN_02072840; once one
    /// fails the rest are not checked); out = balance − cost per slot. When not ok, out becomes the shortage
    /// (−out where negative, else 0).</summary>
    public bool CostCheck(Node n, int[] result)
    {
        bool ok = true;
        for (int i = 0; i < 6; i++)
        {
            if (ok) ok = Balance(i) - n.Cost[i] >= 0;
            result[i] = Balance(i) - n.Cost[i];
        }
        if (!ok)
            for (int i = 0; i < 6; i++) result[i] = result[i] < 0 ? -result[i] : 0;
        return ok;
    }

    /// <summary>FUN_02072870(slot, delta): with delta ≠ 0 the balance is changed, clamped to 0..99999, 0x020B02AC set
    /// and the record's six balances marked dirty (FUN_02073114(record·0x28 + 0x7410, 0x18)).</summary>
    public void AddBalance(int slot, int delta)
    {
        if (delta == 0) return;
        int o = BalanceOffset + slot * 4;
        int v = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(Save.Image.Data.AsSpan(o)) + delta, 0, 99999);
        BinaryPrimitives.WriteInt32LittleEndian(Save.Image.Data.AsSpan(o), v);
        Save.AutoSaveRequested = true;
        Save.Dirty.Add((BalanceOffset, 0x18));
    }

    /// <summary>Set bit <paramref name="n"/> of the save bit arrays at <paramref name="offsets"/> when the first is
    /// clear; then 0x020B02AC and FUN_02073114(offset, 4) for each (FUN_02071790 and the other setters).</summary>
    private bool SetBits(int n, params int[] offsets)
    {
        if (Bit(offsets[0], n)) return false;
        foreach (int off in offsets)
        {
            int w = off + (n >> 5) * 4;
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(Save.Image.Data.AsSpan(w)) | 1u << (n & 31);
            BinaryPrimitives.WriteUInt32LittleEndian(Save.Image.Data.AsSpan(w), v);
            Save.Dirty.Add((w, 4));
        }
        Save.AutoSaveRequested = true;
        return true;
    }

    /// <summary>The save part of FUN_021646F4 (set the node's item as owned), returning the message id it stores
    /// (*param_3), or null for kind 0 / unknown kinds (the original leaves it unset):
    /// 1 FUN_02075F98(koma record, id): FUN_02071360 (+0x8F4 owned and +0x968 new, when not owned) and FUN_02071240
    ///   (series byte +4 → +0x8E4), message 0;
    /// 2 FUN_02071790 (+0xA74), 2; 3 FUN_020717D4 (+0xA7C), 3; 4 FUN_020712C8 (+0x9DC, +0x9E4), 5;
    /// 5 FUN_02071284(target + 1) (+0x8EC), 10; 6 FUN_020718FC (+0x9EC, +0x9F8), 4 (after FUN_02070C84 reads the
    ///   deck for the name); 7 FUN_0207170C(target + 1) (+0xA68), 9;
    /// 8 FUN_02071434 (+0xA24, +0xA2C, then progress 0x800 via FUN_0207120C(0x800, 1)), 8;
    /// 9 FUN_02071558 (+0xA40, +0xA4C, progress 0x100), 6; 10 FUN_02071634 (+0xA58, +0xA60, progress 0x400), 7;
    /// 11 FUN_02071750 (+0xA70), 11.</summary>
    public int? SetOwned(Node n)
    {
        int t = n.Target;
        switch (n.Kind)
        {
            case 1:
                if (_koma.Get(t) is not { } k) { _game.Halt($"J Power: koma {t} is outside koma.bin"); return null; }
                SetBits(t, 0x8F4, 0x968);
                SetBits(k.Series, 0x8E4);
                return 0;
            case 2: SetBits(t, 0xA74); return 2;
            case 3: SetBits(t, 0xA7C); return 3;
            case 4: SetBits(t, 0x9DC, 0x9E4); return 5;
            case 5: SetBits(t + 1, 0x8EC); return 10;
            case 6: SetBits(t, 0x9EC, 0x9F8); return 4;
            case 7: SetBits(t + 1, 0xA68); return 9;
            case 8: if (SetBits(t, 0xA24, 0xA2C)) Save.SetProgressFlags(0x800, true); return 8;
            case 9: if (SetBits(t, 0xA40, 0xA4C)) Save.SetProgressFlags(0x100, true); return 6;
            case 10: if (SetBits(t, 0xA58, 0xA60)) Save.SetProgressFlags(0x400, true); return 7;
            case 11: SetBits(t, 0xA70); return 11;
            default: return null;
        }
    }

    /// <summary>The message id FUN_021646F4 stores for a kind, without changing the save (the owned-node path
    /// 0x0216524C → FUN_02164A58 runs FUN_021646F4 too, whose setters then change nothing).</summary>
    public static int? MessageId(int kind) => kind switch
    { 1 => 0, 2 => 2, 3 => 3, 4 => 5, 5 => 10, 6 => 4, 7 => 9, 8 => 8, 9 => 6, 10 => 7, 11 => 11, _ => null };
}
