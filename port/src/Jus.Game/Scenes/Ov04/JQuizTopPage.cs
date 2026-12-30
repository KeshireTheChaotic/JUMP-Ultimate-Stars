using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// Dispatch 1, JQuizTop_Add 0x02150FF0: the menu with the rounds of 10, 30 and 50 questions. The panel jquiz/top00 comes down
/// in 8 frames, the picture 0x810001 comes in from the right, then one item after the other; the input starts when item 0
/// stands still. An item shows the best time (<see cref="JQuizTime"/>), the most right answers, in yellow when all were right,
/// and the mark 0x12 after a new record (work +0xD, shown once).
/// <para>The items' touch box 0x02160B80 is filled in by the overlay's static initializer 0x021605BC. The first touch moves
/// the focus, a touch on the focused item takes it (+0xAA = 0).</para>
/// </summary>
public sealed class JQuizTopPage : JQuizPage
{
    private const ushort White = 0x7FFF, Perfect = 0x1B5F;

    private readonly TileBackground _panel;
    private readonly Widget _group;                                                   // +0x48
    private readonly SpriteWidget _picture, _cursor;
    private readonly SpriteWidget[] _items = new SpriteWidget[3];                     // +0x70
    private readonly FocusFollow<SpriteWidget> _follow = new();
    private JQuizSlide _groupSlide = new(-0xC0, 8, 8), _pictureSlide = new(0x148, 0x88, 8, 8);
    private readonly JQuizSlide[] _itemSlides;
    private bool _ready;

    /// <param name="item">The focused item (parameter − 1).</param>
    /// <param name="recordItem">The item with a new record, −1 = none (FUN_0214F5B4).</param>
    public JQuizTopPage(JusGame game, JQuizTables tables, int item, int recordItem) : base(game, "Common/button.aar", "jquiz/top_obj_3d.aar")
    {
        _panel = new TileBackground(DsigImage.Load(Res, "jquiz/top00.dig"), AltmMap.Load(Res, "jquiz/top00.atm"));
        AddTitle(0x810000);
        AddBack(() => { Effect(Game, 1); Close(10); });                               // 0x02151F0C
        _group = Stage.Add(new Widget { Y = _groupSlide.Value });
        _picture = Place(_group, Sprite(0x810000, 1, 0x70), 0x148, 0x19);
        _picture.Visible = false;
        _itemSlides = [.. Enumerable.Range(0, 3).Select(i => new JQuizSlide(0x128, 0x50 * i + 0x30, 8, 8 * i + 0x10))];
        var bank = new JQuizBank(Res, "jquiz/top_obj_3d.aar", 0x810000);
        var save = game.Globals.Save.Image.Data;
        for (int i = 0; i < 3; i++)
        {
            var w = _items[i] = Place(_group, Sprite(0x810000, i + 2, 0x70), 0x128, 0x61);
            w.TouchBox = (-0x24, -0x3C, 0x24, 0x40);
            w.Visible = false;
            var time = w.Add(new JQuizTime(bank, 6, 0x13, 0x11, 8, 8, 4) { DrawPrio = 0x6F << 12 });
            time.SetPixelPosition(0x1C, 0x3D);
            time.Set(BitConverter.ToUInt16(save, JQuizScene.BestTimeOffset + 2 * i));
            int best = save[JQuizScene.BestCorrectOffset + i];
            ushort colour = best == (tables.QuestionCounts[i] & 0xFF) ? Perfect : White;   // FUN_0214F554
            foreach (var (motion, x) in new[] { (best == 0 ? 0x13 : best / 10 + 6, 0), (best == 0 ? 0x13 : best % 10 + 6, 8), (0x10, 0x10) })
                Place(w, Sprite(0x810000, motion, 0x6F), x, 0x2E).Actor.Colour = colour;
            if (i == recordItem) Place(w, Sprite(0x810000, 0x12, 0x6F), -0x10, 0x2B);
        }
        _cursor = Stage.Add(Sprite(0x810000, 5, 0x70));                               // the focus skin 0x02151DB8
        _cursor.Visible = false;
        Glows.Add(new PaletteAnimation(Bank(0x810000).Bank.Texture, 0x11, 2, 5) { P16 = 0x7FFF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 });

        Info = new CommonInfo(game, 0x12, title: 2, background: BaseImage);                                  // CommonInfo_Create(0x12, 2, 1, -1)
        SetFocus(item);
        Game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Fade());                                                                  // 0x021520DC
    }

    public int Focus { get; private set; }

    private void SetFocus(int item)
    {
        Focus = item;
        Info!.Show(item + 0x3E);                                                      // 0x02151FF8, message 0x80011000 with flag 1
        _follow.Request(_items[item]);
    }

    protected override void Step()
    {
        _groupSlide.Step();
        _group.Y = _groupSlide.Value;
        _pictureSlide.Step();
        (_picture.X, _picture.Visible) = (_pictureSlide.Value, _pictureSlide.Shown);
        for (int i = 0; i < 3; i++)
        {
            _itemSlides[i].Step();
            (_items[i].X, _items[i].Visible) = (_itemSlides[i].Value, _itemSlides[i].Shown);
        }
        if (!_ready && _itemSlides[0].Ended) _ready = InputOn = true;                 // func_0x021B65CC
        _follow.Update((_, _) => { if (InputOn) Effect(Game, 3); });                  // 0x02151E04
        _cursor.Visible = _itemSlides[Focus].Ended;
        (_cursor.X, _cursor.Y) = _items[Focus].WorldPosition;
    }

    protected override bool Touch(int x, int y)
    {
        int hit = Array.FindIndex(_items, w => w.Visible && w.Contains(x, y));
        if (hit < 0) return false;
        if (hit == Focus) Decide();
        else SetFocus(hit);
        return true;
    }

    /// <summary>0x02151F9C: a ring.</summary>
    protected override void Keys(uint trigger, uint repeated)
    {
        if ((repeated & (uint)PadButtons.Right) != 0) SetFocus(Focus < 2 ? Focus + 1 : 0);
        else if ((repeated & (uint)PadButtons.Left) != 0) SetFocus(Focus < 1 ? 2 : Focus - 1);
        else if ((trigger & (uint)PadButtons.A) != 0) Decide();
    }

    /// <summary>0x02151FF8.</summary>
    private void Decide()
    {
        Effect(Game, 0);
        Close(2);
    }

    protected override void DrawBottom(IScreen screen) => _panel.DrawAt(screen, 0, _group.Y >> 12);
    public override void OnCommMessage(Net.Comm.CommMessage message) { }
}
