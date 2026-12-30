using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuCmnMemberEnt.cpp (CommuMenuCmnMemberEnt_Add 0x02157B7C, frame 0x0215895C, leave 0x0215878C): who is in the group.
/// The page that uses it fills <see cref="Members"/> and <see cref="Local"/>, and answers the callbacks. A machine whose row
/// is the first one gets the OK button (Start) once two are there and nobody is still on the way. Used by the wireless
/// groups (pages 3, 4, 12, 13), the data exchange (8, 9) and the Wi-Fi friends (17, 18).
/// </summary>
public abstract class CommuMemberPage : CommuPage
{
    private const int RowStep = 0x18;

    /// <summary>0x18 bytes at argument +0x10.</summary>
    protected internal struct Member
    {
        public bool Valid, OnTheWay;                        // +0, +1
        public byte[] Name;                                 // +4
    }

    private readonly TileBackground _map;
    private readonly Widget _container;
    private readonly RecordedMotionPlayer _slide;
    private readonly CommuButton _ok;
    private readonly Widget[] _rows;
    private readonly NameWidget[] _names;
    private readonly SpriteWidget[] _waiting, _ready;
    private readonly SpriteWidget _marker;
    private readonly SpriteWidget? _watcherCount;           // with argument +0
    private readonly int _top;                              // +0x78: 8 without the watchers' line
    private readonly int _readyText;                        // +0x6E: what the host reads when it can start
    private int _watchersShown;                             // +0x70
    private bool _slid, _frames, _okPressed, _leaving;      // +0x6C; the frame task runs; +0x6D

    protected readonly Member[] Members;
    protected int Local;                                    // argument +8: this machine's row
    protected bool BackOff;                                 // argument +2
    protected int WatcherCount;                             // argument +1

    /// <param name="host">Argument +5: the first text is the host's.</param>
    /// <param name="watchers">Argument +0: how many watch is shown too.</param>
    /// <param name="exchange">Argument +3: the data exchange's picture and text.</param>
    protected CommuMemberPage(JusGame game, int count, bool host, bool watchers = false, bool exchange = false) : base(game, "Common/button.aar", "Commu/member_obj_3d.aar")
    {
        Members = new Member[count];
        for (int i = 0; i < count; i++) Members[i].Name = new byte[0x14];
        _rows = new Widget[count];
        _names = new NameWidget[count];
        (_waiting, _ready) = (new SpriteWidget[count], new SpriteWidget[count]);

        _map = new TileBackground(DsigImage.Load(Res, "Commu/member.dig"), AltmMap.Load(Res,
            watchers ? "Commu/member_wireless.atm" : exchange ? "Commu/member_data.atm" : "Commu/member.atm"));   // 0x02169F64
        _top = watchers ? 0 : 8;
        _readyText = exchange ? 0x66 : 0x65;

        AddTitle(0x8F0000);
        AddBack(BackReleased);                                                         // 0x02158BD4
        Back.Disabled = true;                                                          // SetState(8)
        var ok = Place(null, Sprite(0x8F0000, 1, 0x60), 0xFF, 0xF);
        ok.TouchBox = (-0x75, -0xB, 0, 0xB);                                           // 0x02169F74
        ok.State.SetIdleMotion(0x8F0001);
        ok.State.SetPressedMotion(0x8F0002);
        ok.Visible = false;
        _ok = new(ok, PadButtons.Start) { Locked = true, Pressed = OkPressed };
        Buttons.Add(_ok);

        _container = Stage.Add(new Widget { Y = 0xC0000 });
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, 0, 0xC0000), (0x10, 0, 0xC0000), (0x18, 0, 0)], [(0, true)], linear: true));
        for (int i = 0; i < count; i++)
        {
            var row = _rows[i] = Place(_container, new Widget { DrawPrio = 0xA0000, Visible = false }, 0x80, _top + 0x48 + i * RowStep);
            _names[i] = Place(row, NameText(6, 0xA0), exchange ? -0x4D : -0x41, -8);   // +0x74
            _waiting[i] = Place(row, Sprite(0x8F0000, 0x12, 0xA0), -8, 0);
            _ready[i] = Place(row, Sprite(0x8F0000, 5, 0xA0), 0x50, 0);
        }
        _marker = Place(_container, Sprite(0x8F0000, 6, 0x7F), 0x80, _top + 0x48);
        _marker.Visible = false;
        AddGlow(0x8F0000, 0x31, 4);
        Place(_container, Sprite(0x8F0000, 0x25, 0x70), 200, _top + 0x3C);
        if (watchers) _watcherCount = Place(_container, Sprite(0x8F0000, 7, 0x70), 0x98, 0xA6);

        Info = new CommonInfo(game, 0xB, title: 0, background: BaseImage);                                    // CommonInfo_Create(0xB, 0, 1, -1)
        Info.Show(host ? 100 : 0x67);
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        _slide.Play(1);
    }

    public int MemberCount => Members.Count(m => m.Valid && !m.OnTheWay);
    public int Watchers => WatcherCount;
    public int OnTheWay => Members.Count(m => m.Valid && m.OnTheWay);
    public string MemberName(int i) => _names[i].Text;
    public bool OkShown => _ok.Widget.Visible;

    // ---- the page's callbacks ----

    /// <summary>+0x20, every frame. It may wait inside; the last value it gives is 0 = the page goes on, 1 = it ends.</summary>
    protected abstract IEnumerable<int> Check();
    /// <summary>+0x24.</summary>
    protected abstract void Decide();
    /// <summary>+0x28.</summary>
    protected abstract void Cancel();
    /// <summary>+0x30: the screen is dark.</summary>
    protected virtual void Dark() { }
    /// <summary>The page's own end, after this screen's.</summary>
    protected abstract void Next();
    /// <summary>The page's own end, when it is over.</summary>
    protected virtual void Ended() { }
    /// <summary>The page's own task, from the end of the fade on.</summary>
    protected abstract void UpdateMembers();

    // ---- tasks ----

    protected void Start() => Run(Main());

    /// <summary>0x021586E0, then 0x02158734 every frame.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        while (!_slid) yield return 0;
        InputOn = true;
        while (!_leaving)
        {
            yield return 0;
            if (_leaving) yield break;
            int end = 0;
            foreach (int f in Check())
            {
                end = f;
                if (f == 0) yield return 0;
            }
            if (end == 0 || _leaving) continue;
            InputOn = false;
            Leave();
        }
    }

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        Run(End());
    }

    /// <summary>0x0215878C.</summary>
    private IEnumerable<int> End()
    {
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Dark();
        Next();
        foreach (int f in Frames(4)) yield return f;
        Ended();
        Finished = true;
    }

    protected override void Step()
    {
        _slide.Step();
        if (!_slide.Playing) _slid = true;                                             // 0x0215891C
        if (Game.Fade.Done && !_leaving) UpdateMembers();
        if (_frames && !_leaving) ShowMembers();
        _frames |= _slid;
    }

    /// <summary>0x0215895C.</summary>
    private void ShowMembers()
    {
        int valid = 0, coming = 0;
        Back.Disabled = BackOff;                                                       // 0x02158674
        for (int i = 0; i < Members.Length; i++)
        {
            ref var m = ref Members[i];
            _names[i].Set(m.Valid && !m.OnTheWay ? m.Name : []);
            _rows[i].Visible = m.Valid;
            if (!m.Valid) continue;
            _waiting[i].Visible = m.OnTheWay;
            _ready[i].Visible = !m.OnTheWay;
            if (m.OnTheWay) coming++;
            valid++;
        }
        _marker.Visible = (uint)Local < Members.Length && Members[Local].Valid;
        if (_marker.Visible) _marker.SetPixelPosition(0x80, _top + 0x48 + Local * RowStep);
        if (_watchersShown != WatcherCount) _watcherCount?.SetMotion(0x8F0000 | (WatcherCount + 7));
        _watchersShown = WatcherCount;
        if (Local != 0) return;
        bool ready = valid >= 2 && coming == 0;
        _ok.Widget.Visible = ready;
        _ok.Locked = !ready;
        if (!ready) _okPressed = false;
        if (!_okPressed) Info!.Show(ready ? _readyText : 100);
    }

    /// <summary>0x02158C1C.</summary>
    private void OkPressed()
    {
        _okPressed = true;
        Effect(Game, 0);
        Decide();
    }

    /// <summary>0x02158BD4, 0x02158760.</summary>
    private void BackReleased()
    {
        if (_leaving) return;
        Effect(Game, 1);
        InputOn = false;
        Cancel();
        Leave();
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _container);
}
