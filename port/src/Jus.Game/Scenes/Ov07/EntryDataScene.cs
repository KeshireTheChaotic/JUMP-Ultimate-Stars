using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// Scene 37 (jus_Scene37_CreateImpl 0x021653CC), CommuMenuEntryDataEnt.cpp: CommuMenuEntryDataEnt_Add_Core 0x021653FC. After a
/// communication battle it shows the deck of each other player whose record is still there (the deck on the top
/// screen, the name on the bottom) and asks whether to keep record and deck in this save. The task runs the states of table
/// 0x02168BD4 (setter FUN_02165D48):
/// <list type="bullet">
/// <item>0 (0x02165E5C) message 0x6E; "no" → 1; the same person is stored already → write over it → 2; a free place
/// (FUN_02072090) → 3; none → 4.</item>
/// <item>1, 2, 3 (0x02165F3C, 0x02165FA8, 0x02166014) messages 0x6F, 0x70, 0x71, then the next player (0x02165D7C).</item>
/// <item>4 (0x02166080) message 0x72; "no" → 0, "yes" → the end with exit code 1: the exit goes Back to the deck select in
/// mode 12, which deletes a deck and comes back with argument 1 (or 2 without having deleted one).</item>
/// <item>5 (0x02166114), the first state when the scene's argument is 1: store without asking, message 0x73.</item>
/// </list>
/// </summary>
public sealed class EntryDataScene : CommuPage
{
    private readonly CommuDeckView _deck;
    private readonly SpriteWidget _plate;
    private readonly NameWidget _name;
    private readonly DatabaseFade _dim = new();               // the fader 0x0214BD70
    private int _state;                                       // +0x1C
    private int _slot;                                        // +0x20
    private int _exit;                                        // +0x24
    private bool _ended;

    public EntryDataScene(JusGame game, int arg) : base(game, "Commu/entry_3d.aar")
    {
        _state = arg == 1 ? 5 : 0;
        while (_slot < Players && !(_slot != LocalSlot && Valid(_slot))) _slot++;
        if (_slot >= Players) _state = 1;
        _deck = new CommuDeckView(game, Res);
        _plate = Place(null, Sprite(0x810000, 0, 0x80), 0x80, 0x28);
        _name = Place(null, NameText(0, 0x7F), 0x49, 0x26);
        _plate.Visible = _name.Visible = false;
        if (_state != 1)
        {
            ShowPlayer();
            _name.Visible = _plate.Visible = true;
        }
        Window.DimBackground = false;                                                  // func_0x021BAD80(win, 0)
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        _dim.Start(9, 0, 0x3C);                                                        // FUN_02073F24
        Run(Main());
    }

    /// <summary>The player shown (for tests).</summary>
    public int Slot => _slot;
    public string ShownName => _name.Text;

    private int Players => Game.Globals.Battle.I32(4);                                 // 0x020AFE94
    private int LocalSlot => Game.Globals.Battle.I32(8);                               // 0x020AFE98
    private Span<byte> Record(int slot) => Game.Globals.PlayerRecords.Of(slot);        // FUN_02070CDC
    private byte[] Deck(int slot) => BattleDeckCopies.Of(Game.Globals)[slot] ?? new byte[ComicDeck.RecordSize];   // FUN_02070CA4
    /// <summary>FUN_020725AC.</summary>
    private static bool IsRecord(ReadOnlySpan<byte> record) => BinaryPrimitives.ReadInt32LittleEndian(record[0x3C..]) != 0;
    private bool Valid(int slot) => slot < 4 && IsRecord(Record(slot));

    /// <summary>FUN_02165BE4, FUN_02165C30.</summary>
    private void ShowPlayer()
    {
        _deck.Show(Deck(_slot));
        _name.Set(Record(_slot)[..0x14]);
    }

    /// <summary>0x02165D04, then the states.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        Effect(Game, 0xB);
        while (!_ended)
        {
            yield return 0;
            if (_state == 5) Store(ReceivedDecks.Add(Game), Record(_slot), Deck(_slot));
            foreach (int f in ShowAndWait(_state switch { 0 => 0x6E, 1 => 0x6F, 2 => 0x70, 3 => 0x71, 4 => 0x72, _ => 0x73 })) yield return f;
            bool yes = Window.Answer == 0;                                             // func_0x021BACFC
            switch (_state)
            {
                case 0 when !yes: _state = 1; break;
                case 0:
                    int at = ReceivedDecks.Find(Game, Record(_slot));
                    _state = 2;
                    if (at < 0)
                    {
                        at = ReceivedDecks.Add(Game);
                        _state = at < 0 ? 4 : 3;
                    }
                    if (at >= 0) Store(at, Record(_slot), Deck(_slot));
                    break;
                case 4 when !yes: _state = 0; break;
                case 4:
                    _exit = 1;
                    _ended = true;
                    break;
                default: Next(); break;
            }
        }
        InputOn = false;                                                               // 0x02165A60
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();
        Game.Globals.Director.ExitCode = _exit;                                        // DAT_020AFCB8
        Finished = true;
    }

    /// <summary>0x02165D7C: this record is used up; go to the next player with one.</summary>
    private void Next()
    {
        if (_slot < Players)
        {
            Record(_slot).Clear();                                                     // FUN_020725A0
            do
            {
                if (_slot >= Players) break;
                _slot++;
                if (_slot == LocalSlot) _slot++;
            }
            while (!Valid(_slot));
        }
        if (_slot >= Players) { _ended = true; return; }
        ShowPlayer();
        _state = 0;
    }

    /// <summary>FUN_02165C90. Where it came from (+0x36): 2 Wi-Fi, 3 wireless. State 5 does not check for a full list
    /// (<paramref name="at"/> = -1) and the original then writes in front of it; the port leaves the save alone.</summary>
    private void Store(int at, ReadOnlySpan<byte> record, ReadOnlySpan<byte> deck)
    {
        if (at >= 0) ReceivedDecks.Store(Game, at, record, deck, (byte)(Game.Comm.Wrappers.IsWiFi ? 2 : 3));
    }

    protected override void Step() => _dim.Step();                                     // 0x02165CDC

    protected override void DrawBottom(IScreen screen)
    {
        // kind 9, mask 0x3C: BG2, BG3, OBJ and backdrop become darker; the 3D layer and the window stay
        int d = -_dim.Bottom.Value;
        if (d == 0) return;
        var px = screen.Pixels;
        for (int i = 0; i < px.Length; i++)
        {
            uint c = px[i];
            uint r = (c >> 16 & 0xFF) * (uint)(16 - d) >> 4, g = (c >> 8 & 0xFF) * (uint)(16 - d) >> 4, b = (c & 0xFF) * (uint)(16 - d) >> 4;
            px[i] = 0xFF000000 | r << 16 | g << 8 | b;
        }
    }

    protected override void DrawTop(IScreen screen)
    {
        _deck.Draw(screen);
    }
}
