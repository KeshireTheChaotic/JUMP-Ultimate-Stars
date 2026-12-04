using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Scenes.Ov00;

/// <summary>EndingPiece_Create (0x0215B084), the title-order and illustration presentation.
/// The original selects unlocked series using 0x020B0B9C, loads TitleOrder.bin records of
/// 0x58 bytes, and creates the illustration and title BG via FUN_0215C628 / FUN_0215C7D8.
/// This first presentation pass uses those resources and the original entry/exit motions'
/// direction. The four overlapping piece tasks, exact blend transitions, character
/// demonstrations and controller timing in 0x0215CBBC..0x0215DF38 remain to be translated.
/// </summary>
public sealed class EndingPiece
{
    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly AlftFont _font;
    private readonly TileBackground _infoTop, _infoBottom, _bgTop, _bgBottom;
    private readonly List<byte[]> _records = [];
    private ResourceManager? _pieceRes;
    private TileBackground? _title;
    private SpriteActor? _top, _bottom;
    private int _index, _frames, _total;
    private bool _started;
    public bool RequestStaffRoll { get; private set; }
    public int SeriesCount => _records.Count;
    public int CurrentSeries => _index < _records.Count ? BinaryPrimitives.ReadInt32LittleEndian(_records[_index]) : 0;

    public EndingPiece(JusGame game)
    {
        _game = game;
        _res = new ResourceManager(game.Platform.Assets);
        _res.Mount("ending/ending.aar");
        _res.Mount("demo/demo.aar");
        _font = AlftFont.Load(game.Platform.Assets, "font/jskfont.aft");
        _infoTop = Bg("info/bg.dig", "info/bg.atm");
        _infoBottom = Bg("info/bg.dig", "info/bg.atm");
        _bgTop = Bg("ending/bg.dig", "ending/bg_00.atm");
        _bgBottom = Bg("ending/bg.dig", "ending/bg_00.atm");
        byte[] order = _res.Read("ending/TitleOrder.bin");
        byte[] save = game.Globals.Save.Image.Data;
        for (int o = 0; o + 0x58 <= order.Length; o += 0x58)
        {
            int id = BinaryPrimitives.ReadInt32LittleEndian(order.AsSpan(o));
            if (id == 0) break;
            // 0x020B0B9C - 0x020B02B8 = 0x8E4.
            if (id > 0 && id < 64 && (save[0x8E4 + id/8] & (1 << (id%8))) != 0)
                _records.Add(order.AsSpan(o,0x58).ToArray());
        }
    }

    private TileBackground Bg(string dig, string atm)
        => new(DsigImage.Load(_res,dig),AltmMap.Load(_res,atm));

    public void Start()
    {
        _started = true;
        _frames = 0;
        if (_records.Count != 0) Load();
    }

    private void Load()
    {
        int id = CurrentSeries, slot = (id - 1)/3, bank = 0xA00000 + slot*6;
        _pieceRes = new ResourceManager(_game.Platform.Assets);
        _pieceRes.Mount("ending/ending.aar");
        _pieceRes.Mount($"ending/illust_{slot:D2}.aar");
        var cells = new DstxBank(_pieceRes.Read(bank,(byte)'@'));
        var motions = new AlmtMotionSet(_pieceRes.Read(bank,(byte)'A'));
        _top = new SpriteActor(cells,motions,0xA00000+(id-1)*2);
        _bottom = new SpriteActor(cells,motions,0xA00001+(id-1)*2);
        string code = _game.Tables!.SeriesCodes[id];
        _title = Bg($"demo/{code}_title.dig",$"demo/{code}_title.atm");
    }

    public void Update()
    {
        if (!_started || RequestStaffRoll) return;
        _total++;
        _frames++;
        _top?.Update(); _bottom?.Update();
        // The original uses two moving groups followed by controller waits;
        // this pass preserves the full title sequence, not their exact overlap.
        if (_records.Count == 0)
        {
            if (_frames >= 90) RequestStaffRoll = true;
        }
        else if (_frames >= 256)
        {
            _frames = 0;
            if (++_index >= _records.Count) RequestStaffRoll = true;
            else Load();
        }
    }

    public void Draw(IScreen top,IScreen bottom)
    {
        _infoTop.ScrollX = -(_total>>2); _infoTop.ScrollY = _total>>2;
        _infoBottom.ScrollX = _infoTop.ScrollX; _infoBottom.ScrollY = _infoTop.ScrollY;
        _infoTop.Draw(top); _infoBottom.Draw(bottom);
        _bgTop.DrawOver(top); _bgBottom.DrawOver(bottom);
        if (!_started || _top is null || _bottom is null || _index >= _records.Count) return;
        int slide = _frames < 32 ? (32-_frames)*4 : _frames >= 224 ? (_frames-224)*4 : 0;
        _title?.DrawAt(bottom,slide,0);
        _top.X = 128-slide; _top.Y = 96; _top.Draw(top);
        _bottom.X = 128+slide; _bottom.Y = 96; _bottom.Draw(bottom);
        byte[] row = _records[_index];
        for (int i=0;i<3;i++)
        {
            int o = 4+i*0x1C;
            int len = Array.IndexOf(row,(byte)0,o,0x1C);
            var line = row.AsSpan(o,(len<0?o+0x1C:len)-o);
            if (line.Length == 0) continue;
            var canvas = new TextCanvas(_font,120,16) { PaletteIndex=2 };
            canvas.Print(line);
            canvas.Draw(bottom, 96+slide, 120+i*16);
        }
    }
}
