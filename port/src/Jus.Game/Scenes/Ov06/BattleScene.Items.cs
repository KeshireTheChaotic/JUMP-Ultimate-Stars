using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The items (<see cref="BattleMapItems"/>, BattleMapItem.cpp) wired into the battle:
/// <list type="bullet">
/// <item>BattleMapInit 0x02161CB4 → BattleMapLoadItem 0x021644C4 with jpower = Battle_Add kind 0 (work +0x154) and
/// symbol = FUN_02150F68(rule); initialized before character creation, as in the original.</item>
/// <item>The task FUN_021650D0 (0x8A000) after the shots (0x88000).</item>
/// <item>Drops: FUN_0215D258(chara, kind, i) — r = rand % 3, vx = r·0x200 + 0x300 (negated for odd i), vy = r·0x200 − 0x600 —
/// from the KO handler FUN_0215CE28 (kind-0 battles: deck entry +0x13 (rank) picks 0x02172188 {one, four}; four with
/// i = 4…1 when the victim's collision +0x154 has neither 0x40 nor 0x80, else one with i = the node's flip; then
/// FUN_0215D1F4: one coin 0xC0 per dropped target point, not when fallen), from the KO wait FUN_0215CA44 (0x1C × (rand %
/// 3 + 4)), and note command 0xB FUN_021585D4 (0x0217214C[a4] at the character + (a5, a6) px, mirrored with the facing,
/// velocity (s8 a7, s8 a8) · 0x100).</item>
/// <item>The CPU's field objects carry the item data +0x20 / +0x22 (BattleScene.Objects.cs).</item>
/// <item>Drawing: the items are objects with nodes, drawn in the 3D layer (BattleScene.Draw.cs).</item>
/// </list>
/// </summary>
public sealed partial class BattleScene
{
    private BattleMobFile? _mobFile;
    private BattleMapItems? _items;
    private readonly List<PaletteAnimation> _itemPalettes = [];

    /// <summary>The item work (null without a .mob, the item archives or the JUS item tables).</summary>
    public BattleMapItems? Items => _items;

    private void InitItems(int battleKind, int rule)
    {
        if (_mobFile is not { } mob || _objMan is null || _tables is null) return;
        var raw = _game.Globals.Battle;
        try
        {
            var tables = _tables.ReadRange(BattleMapItems.TableAddress, 0x4C);
            var tutorial = _tables.ReadRange(BattleMapItems.TutorialBoxTableAddress, 12);
            int block = mob.ItemOffset;
            int data = block + 4;
            bool jpower = battleKind == 0, symbol = BattleMapItems.SymbolRule(rule);
            int symbolNo = raw.I32(0x14);                                            // 0x020AFEA4
            _res.Mount("item/item.aar");
            uint p = BinaryPrimitives.ReadUInt32LittleEndian(_tables.ReadRange(BattleMapItems.ArchiveTableAddress + (uint)mob.Data[data] * 4, 4));
            var s = _tables.ReadRange(p, 16);
            int nul = Array.IndexOf(s, (byte)0);
            string arc = System.Text.Encoding.ASCII.GetString(s, 0, nul < 0 ? s.Length : nul);
            var sources = new List<(DstxBank, AlmtMotionSet)>();
            void Load(string name, int id)
            {
                _res.Mount(name);
                sources.Add((new DstxBank(_res.Read(id, (byte)'@'), t => _res.Read(t, (byte)'B')), new AlmtMotionSet(_res.Read(id, (byte)'A'))));
            }
            Load(arc, 0x300000);
            AddItemPalettes(sources[^1].Item1.Texture, [0x11, 0x21, 0x31, 0x41, 0x71, 0x81]);
            if (jpower)
            {
                Load("item/J_Power.aar", 0x3000A0);
                AddItemPalettes(sources[^1].Item1.Texture, Enumerable.Range(1, 11).Select(i => i * 0x10 + 1));
            }
            if (symbol)
            {
                Load($"item/symbol{symbolNo / 10 % 10}{symbolNo % 10}.aar", 0x3000C0);
                AddItemPalettes(sources[^1].Item1.Texture, []);
            }
            byte[]? col = null;
            try { col = _res.Read("chr/col/item.bin"); } catch (FileNotFoundException) { }   // Battle_PrmDataInit(2, 0)
            var stage = _game.Globals.Stage.Raw;
            _items = new BattleMapItems(_objMan, new ItemHost(this), new BattleColWorks(_tables, col), mob.Data, block,
                jpower, symbol, raw.Raw[0x2B] != 0, raw.I32(0x10), symbolNo, _res.Read("item/itemprob.ipf"), tables, tutorial, sources,
                jpowerAdd: (i, add) =>                                               // 0x020AFF3C = stage work +0x60 (s16)
                {
                    int o = 0x60 + i * 2;
                    if (o + 2 > stage.Length) return;
                    BinaryPrimitives.WriteInt16LittleEndian(stage.AsSpan(o), (short)(BinaryPrimitives.ReadInt16LittleEndian(stage.AsSpan(o)) + add));
                });
            foreach (var (bank, set) in sources) _effects.Register(bank, set);          // FUN_0206C7FC finds 0x3000xx
            try                                                                         // the strike motions 0x50000D + n
            {
                _res.Mount(_setup.Teams(_game) ? "battle/marker_t.aar" : "battle/marker_b.aar");
                _items.StrikeSources.Add((new DstxBank(_res.Read(0x500000, (byte)'@'), t => _res.Read(t, (byte)'B')), new AlmtMotionSet(_res.Read(0x500000, (byte)'A'))));
            }
            catch (Exception e) when (e is IOException or KeyNotFoundException or InvalidDataException) { }
        }
        catch (Exception e) when (e is IOException or KeyNotFoundException or InvalidDataException or NotSupportedException)
        {
            _game.Platform.Log($"Battle: items not loaded ({e.Message})");
            _items = null;
        }
    }

    /// <summary>BattleMapLoadItem 0x021644C4 and FUN_021664CC initialize the shared item palettes.</summary>
    private void AddItemPalettes(DsigImage image, IEnumerable<int> rotating)
    {
        if (image.Palette555.Length > 1)
            _itemPalettes.Add(new PaletteAnimation(image, 1, 1, 3) { P16 = 0x4FFD, P18 = 0x1F, Dir19 = 1 });
        foreach (int index in rotating)
            if (index < image.Palette555.Length)
                _itemPalettes.Add(new PaletteAnimation(image, index, 1, 4) { P16 = 1 });
    }

    /// <summary>The task FUN_021650D0 (0x8A000).</summary>
    private void ItemsTask()
    {
        var raw = _game.Globals.Battle;
        foreach (var palette in _itemPalettes) palette.Update();
        if (_hitStop.Runs(0x20000))                                                 // the map task's group (BattleMapInit 0x02161CB4)
            _items?.Task(raw.I32(0x10), raw.I32(0x18));                            // 0x020AFEA0 / 0x020AFEA8
    }

    /// <summary>FUN_0215D258(chara, kind, i).</summary>
    private void DropFromChara(int player, int kind, int i)
    {
        if (_items is null || _fighters.ElementAtOrDefault(player) is not { } f) return;
        uint r = _items.RandomMod3();
        int vx = (short)(r * 0x200 + 0x300);
        if ((i & 1) != 0) vx = (short)-vx;
        _items.Spawn(kind, f.Move.X, f.Move.Y, (short)vx, (short)(r * 0x200 - 0x600));
    }

    /// <summary>The item part of FUN_0215CE28 after the rules (see the class remarks).</summary>
    private void KoDrops(int player, bool fell, int dropped)
    {
        if (_items is null || fell || _fighters.ElementAtOrDefault(player) is not { } f) return;
        if (_setup.Kind == 0 && _tables is not null)
        {
            int rank = _decks.ElementAtOrDefault(player)?.Current?.Rank ?? 0;
            var t = _tables.ReadRange(0x02172188u + (uint)rank * 2, 2);
            uint r154 = f.Col?.Received154 ?? 0;
            if ((r154 & 0x40) == 0 && (r154 & 0x80) == 0)
                for (int i = 4; i > 0; i--) DropFromChara(player, t[1], i);
            else DropFromChara(player, t[0], f.FacingLeft ? 1 : 0);                 // FUN_0215B62C
        }
        for (int i = 0; i < dropped; i++) DropFromChara(player, 0xC0, i);           // FUN_0215D1F4(chara, …, 1)
    }

    /// <summary>FUN_0215CA44's drops.</summary>
    private void WaitDrops(int player)
    {
        if (_items is null) return;
        uint r = _items.RandomMod3();
        for (int i = (int)r + 4; i != 0; i--) DropFromChara(player, 0x1C, i);
    }

    /// <summary>FUN_02157A44 command 0xB → FUN_021585D4(track, a4, a5, a6, a7, a8).</summary>
    private void SubscribeItemNotes(Fighter f)
    {
        f.Notes.Note += n =>
        {
            if (!BattleNoteCommands.TryRead(n, out int cmd, out int a4) || cmd != 0xB || _items is null || _tables is null) return;
            if ((uint)a4 >= 16) return;
            int kind = _tables.ReadRange(0x0217214Cu + (uint)a4, 1)[0];
            int dx = n.S16(6) * 0x100, vx = (sbyte)n.S16(0xA);
            if (f.FacingLeft) { dx = -dx; vx = (short)-vx; }                        // FUN_0215793C (track +0x7C's flip)
            _items.Spawn(kind, dx + f.Move.X, f.Move.Y + n.S16(8) * 0x100, (short)(((sbyte)vx) << 8), (short)(((sbyte)n.S16(0xC)) << 8));
        };
    }

    private sealed class ItemHost(BattleScene s) : IBattleItemHost
    {
        private readonly BattleMtRandom _rng = new(s._game.BattleRandom);
        public IBattleRandom Random => _rng;
        public void PlaySe(int arc, int n) => s._game.Platform.Sound.PlayEffect(arc, n);
        public void Effect(uint id, int x, int y) => s._effects.Spawn(id, x, y);
        public void CharaEffect(int player, uint id)
        {
            if (s._fighters.ElementAtOrDefault(player) is not { } f) return;          // p = −1 reads past the table: not reproduced
            s._effects.SpawnOnChara(id, () => (f.Move.X >> 8, f.Move.Y >> 8), true);
        }
        public int PlayerCount => s._fighters.Length;
        public int Rank(int player) => s._flow?.Rules.Rank.ElementAtOrDefault(player) ?? 0;
        public bool RulesActive => s._flow?.Rules.Active ?? false;
        public int RuleMode => s._flow?.Rules.Mode ?? 0;
        public void BumpScore(int player)
        {
            if (s._flow?.Rules is not { } r) return;
            if (player >= 0 && player < 4) r.Score[player]++;
            else if (player == -1) r.Survivors++;                                    // +0x1C − 4 = +0x18
        }
        public int RemainingTarget
        {
            get
            {
                if (s._flow?.Rules is not { } r || !r.TargetMode) return 0;
                int sum = 0;
                for (int i = 0; i < r.Count && i < 4; i++) sum += r.Score[i];
                int v = (r.Target & 0xFF) - sum;
                return v < 0 ? 0 : v;
            }
        }
    }
}
