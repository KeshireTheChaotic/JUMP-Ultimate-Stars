using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The characters' GN generator nodes (<see cref="BattleGenerators"/>) and the effect creators CharaData registers
/// for them (FUN_02074728): ids base + 0x38 … + 0x5F (0x7C100 / 0xA4500: + 0x66) from the template made of the
/// character archive's resource base + 0x38, and ids base + type·0x20 … + 0x1F (0x7C100 / 0xA4500 with type 3: + 7,
/// 0x19 ids) from the variant archive ("_" + (type + 1), loaded in battle because FUN_0215F578 passes +0x8F = 1). The
/// template's motions come from the motion set of the same id; its bank is the DSTX of that id.
/// </summary>
public sealed partial class BattleScene
{
    private readonly Dictionary<Fighter, BattleGenerators> _generators = [];
    private readonly HashSet<int> _effectSources = [];

    private void AttachGenerators(Fighter f)
    {
        AlodFile? tree = null;
        try { tree = new AlodFile(_res.Read(f.Base, (byte)'C')); }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or InvalidDataException) { }
        _generators[f] = new BattleGenerators(f.Motions, tree);
        RegisterCharaEffects(f);
        AttachPursuer(f);
        var notes = f.Notes;
        notes.Note += n =>
        {
            if (!BattleNoteCommands.TryRead(n, out int cmd, out _)) return;
            if (!_generators.TryGetValue(f, out var g)) return;
            if (cmd == 4) g.RemoveAll();                                            // FUN_0206C650(track +0x88)
            else if (cmd == 5) g.RemoveOldest();                                    // FUN_0206C760(track +0x88)
        };
    }

    /// <summary>FUN_0206C650(**(chara +0x1A0)) for a player: the chara-data block's +0 is the current CharaData's +8
    /// (FUN_0215F578's last store), the SP01 node whose children are the GN nodes, so the call destroys every live
    /// effect linked to the current koma's GN01…GN09 (as note command 4 does with track +0x88). Callers: attack state
    /// 0x02159EF8 (first frame), FUN_0215A978 (twice), FUN_0215BEA8, FUN_0215BF70, FUN_0215C278, the pit entry
    /// FUN_0215C360, 0x0215C704 (first frame), the guard exit 0x0215EED8 and the koma switch (FUN_0215F324 from
    /// FUN_02157328).</summary>
    private void ResetGenerators(int player)
    {
        if (_fighters.ElementAtOrDefault(player) is { } f && _generators.TryGetValue(f, out var g)) g.RemoveAll();
    }

    /// <summary>The GN evaluation in the character's motion task (0xC0000, before the step).</summary>
    private void StepGenerators(Fighter f)
    {
        if (!_generators.TryGetValue(f, out var g)) return;
        g.Evaluate(f.Sprite.MotionId, f.MotionStarts, f.Sprite.Frame,
            (node, id) => BattleGenerators.Spawn(_effects, node, id, () => (f.X >> 8, f.Y >> 8), () => f.FacingLeft));
    }

    private void RegisterCharaEffects(Fighter f)
    {
        int b = f.Base & 0xFFFF00;
        RegisterEffectTemplate(b + 0x38, null);
        int type = f.Koma.CharaType;
        int id = b + type * 0x20;
        if ((b == 0x7C100 || b == 0xA4500) && type == 3) id += 7;
        RegisterEffectTemplate(id, f.Archive[..^4] + "_" + (type + 1) + ".aar");
    }

    /// <summary>
    /// FUN_02074728 / FUN_02074CF4: FUN_02074C74(first) = FUN_02010ADC(0, first), which builds the template from the 'C'
    /// node found by the ranged search FUN_02010644(first | 0x43000000) (FUN_02010990); with none it returns 0 and the range
    /// is not registered (no log: the original is silent). The template's widget then plays the first motion from
    /// <paramref name="resId"/> upward that exists (the FUN_02023894 loop), so its bank is that motion's SP01 TextureID at
    /// frame 0 (<see cref="BattleShotNodeLookup.TextureId"/>; an '@' bank at the id itself when there is one). The range is
    /// then FUN_020107F4(FUN_02074540, first, count), once per id (FUN_0201088C).
    /// </summary>
    private void RegisterEffectTemplate(int resId, string? archive)
    {
        if (!_effectSources.Add(resId)) return;                                 // FUN_0201088C: already registered
        if (archive is not null && _variantsMounted.Add(archive)) _res.Mount(archive);
        if (!_res.FindRanged(resId, (byte)'C').Any()) return;                   // FUN_02074C74 returned 0
        try
        {
            var (a, e) = _res.FindRanged(resId, (byte)'A').First();
            var motions = new AlmtMotionSet(_res.Read(a, e));
            int first = motions.Motions.Select(m => m.Id).Where(m => m >= resId).DefaultIfEmpty(-1).Min();
            DstxBank? bank = null;
            try { bank = new DstxBank(_res.Read(resId, (byte)'@'), t => _res.Read(t, (byte)'B')); }
            catch (FileNotFoundException) { }
            if (bank is null && first >= 0)
            {
                _shotNodes ??= new BattleShotNodeLookup(_res, _game.Platform.Log);
                if (_shotNodes.TextureId(motions, first, 0) is { } tex)
                    bank = new DstxBank(_res.Read(tex, (byte)'@'), t => _res.Read(t, (byte)'B'));
            }
            if (bank is null) throw new FileNotFoundException("no bank for its first motion");
            _effects.Register(bank, motions, BattleDrawable.DefaultDrawPrio);    // template: the drawable default (FUN_02074C74)
        }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or IOException or InvalidDataException or NotSupportedException or InvalidOperationException)
        {
            _game.Platform.Log($"Battle: character effect template 0x{resId:X} not loaded ({e.Message})");
        }
    }
}
