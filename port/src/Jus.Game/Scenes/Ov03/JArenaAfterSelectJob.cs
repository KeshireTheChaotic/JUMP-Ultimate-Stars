using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Jobs 0x11..0x13, the choice after a match: <c>JArenaRankBtlAfterSelect::JARBAftSel_AddSub</c> 0x02158ABC
/// (<see cref="JArenaDirectionPage"/> has the common part). Mode = job − 0x11.
/// - Emblem 0x830005; CommonInfo 7 (mode 1: 8), help messages of table 0x0215D554 (3 per mode, −1 = none).
/// - Items 0x820000 + table 0x0215D530 (3 per mode, −1 = none) at (168, 76 + 32·i), mode 2 at (168, 64 + 32·i) [0x82], 4 frames
///   apart, linked in a ring; when an item has arrived the first one takes the focus (0x02159A70). Input is off until the last one
///   is there (0x02159980 / 0x02159990). There is no back button.
/// - Focus skin 0x02159C38: 0x820013 at (0, 1) [0x81], in front of the item; its palette colours 0x21..0x26 glow to 0x8DF in 30
///   steps (CommonPaletteAnime kind 5).
/// - Decide: SE 0x78/0 and lock (0x02159AF0), then 0x02159B08: the host's direct byte = table 0x0215E740 (3 per mode), cursor 0,
///   leave; the end 0x02159828 ends the job with next 0x21.
/// </summary>
public sealed class JArenaAfterSelectJob : JArenaDirectionPage
{
    private readonly int _mode;
    private readonly SpriteWidget[] _items;                                   // +0x3C
    private readonly SpriteWidget _skin;
    private readonly PaletteAnimation _glow;                                  // +0x50
    private readonly PadRepeat _pad = new();
    private int _direct;

    /// <summary>The focused item (0 before one has the focus).</summary>
    public int Cursor => Math.Max(0, Array.FindIndex(_items, it => (it.State.Flags & 1) != 0));
    public bool InputEnabled => (Plates.State.Flags & 1) != 0 && Allowed(Plates) && _items.All(it => (it.State.Flags & 4) == 0);
    public int ItemCount => _items.Length;

    public JArenaAfterSelectJob(JArenaScene host, int job) : base(host, 5, job == 0x12 ? 8 : 7)
    {
        _mode = job - 0x11;
        _glow = new PaletteAnimation(Art.Bank.Texture, 0x21, 6, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        Plates.ChildDelay = 4;
        Plates.State.OnStart(0x10, () => SetInput(Plates, false));
        Plates.State.OnEnd(0x10, () => SetInput(Plates, true));
        var items = new List<SpriteWidget>();
        for (int i = 0; i < 3; i++)
        {
            int motion = JArenaScene.Message(Game, 0x0215D530, _mode * 3 + i), index = i;
            if (motion < 0) continue;
            var it = AddSliding(motion, 0xA8, ItemY(i), 0x82);
            it.State.OnStart(1, () => ShowInfo(index));                       // 0x02159BC8
            it.State.OnStart(4, () => { Game.Platform.Sound.PlayEffect(0x78, 0); AlWidgetState.InputLockAll = true; });
            it.State.OnEnd(4, () => { _direct = DirectByte(index); Leave(); });
            it.State.OnEnd(0x10, () => { if (index == 0) it.State.SetState(it, 1); else it.State.ClearState(it, 1); });
            items.Add(it);
        }
        _items = [.. items];
        _skin = Stage.Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820013) { Layer = SpritePlane, DrawPrio = 0x81 << 12 });
        _skin.X = 0x180000;
        _skin.Y = 0x100000 + 0x1000;
        ShowInfo(0);
        Open();
    }

    private int ItemY(int item) => (_mode == 2 ? 0x40 : 0x4C) + 0x20 * item;

    private int DirectByte(int item) => Game.Tables is { } t ? t.ReadRange(0x0215E740u + (uint)(_mode * 3 + item), 1)[0] : 0;

    /// <summary>FUN_02159C04.</summary>
    private void ShowInfo(int item)
    {
        if (JArenaScene.Message(Game, 0x0215D554, _mode * 3 + item) is >= 0 and var message) Info.Show(message);
    }

    protected override void DirectionShown()
    {
        base.DirectionShown();
        Plates.State.SetState(Plates, 1);                                     // 0x02159A18
    }

    protected override void HandleInput(InputState input)
    {
        uint trg = (uint)input.Trigger, keys = trg | _pad.Update((uint)input.Held);
        if (!InputEnabled || _items.Length == 0) return;
        int n = _items.Length, focused = Cursor;
        for (int i = 0; i < n; i++)                                           // box 0x0215E738
        {
            if (!JArenaScene.Touches(input, _items[i].X >> 12, _items[i].Y >> 12, (-0x32, -0xC, 0x32, 0xE))) continue;
            if (i == focused) _items[i].State.SetState(_items[i], 4);
            else MoveFocus(i);
            return;
        }
        if ((keys & 1) != 0) MoveFocus((focused + n - 1) % n);
        else if ((keys & 2) != 0) MoveFocus((focused + 1) % n);
        else if ((trg & 0x10) != 0) _items[focused].State.SetState(_items[focused], 4);
    }

    private void MoveFocus(int to)
    {
        Game.Platform.Sound.PlayEffect(0x78, 3);
        _items[to].State.SetState(_items[to], 1);
    }

    protected override void AfterStage()
    {
        int f = Array.FindIndex(_items, it => (it.State.Flags & 1) != 0);
        if (f >= 0) { _skin.X = _items[f].X; _skin.Y = _items[f].Y + 0x1000; }   // 0x02159CE4
        _glow.Update();
    }

    protected override void Finish() => Host.EndDirectJob(0x11 + _mode, _direct);
}
