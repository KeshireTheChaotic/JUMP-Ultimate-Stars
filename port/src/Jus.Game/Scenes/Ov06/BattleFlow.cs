namespace Jus.Game.Scenes.Ov06;

/// <summary>What the battle main loop asks of the rest of the battle (world, HUD, fades, sound). BattleScene
/// implements it; the comments name the original calls.</summary>
public interface IBattleFlowHost
{
    /// <summary>FUN_0207382C: one fade step; true when the fade has ended.</summary>
    bool FadeStep();
    /// <summary>FUN_02073EBC(3, 1): fade to black.</summary>
    void FadeOut();
    /// <summary>FUN_0214D9C8: top display blend (0x0214DA28(…, 1, 0x3E)) and the stage music.</summary>
    void StartStageMusic();
    /// <summary>The non-rule part of FUN_0214DA44 (and FUN_021683E4 before it): markers on (FUN_02168590), window
    /// on (FUN_02154468(…, 1)), comic deck +0x1912 = 1, every chara +0xF5 = 1 (attacks may start, FUN_02159D7C;
    /// walking and jumping work from the first frame).</summary>
    void BattleBegin();
    /// <summary>The local player's marker (battle +0xF0, player +0x15C): FUN_021683B8 pulses it from the start demo on
    /// (0x0214DAFE), FUN_021683E4 lets it shrink back when the battle begins (0x0214DB3C).</summary>
    void MarkerPulse(bool on) { }
    /// <summary>First hit-stop frame of FUN_0214DBCC: object manager FUN_02083810(1), map FUN_02162D18, shots
    /// FUN_0216AC78, object control FUN_02168CCC; players in <paramref name="moverMask"/> keep moving (move object
    /// +0x34 &amp;= ~0x200), the others get FUN_02156F6C(chara, 1); world task FUN_020316E4(0x0FFDF900 | mask).</summary>
    void EnterHitStop(int moverMask);
    /// <summary>End of a hit-stop: FUN_020316E4(world, −1), FUN_02083810(0), FUN_02162D28, FUN_0216ACA0,
    /// FUN_02168CE0, FUN_02156F6C(chara, 0) for all, display +0x8F8 = 0 (FUN_0214E374).</summary>
    void LeaveHitStop();
    /// <summary>FUN_0214E22C's FUN_0214E374(display 0x0203B3E4 +0x88, 6): the top display's master brightness during
    /// the hit-stop (BattleDisplay.cs).</summary>
    void HitStopDisplay(int value) { }
    /// <summary>0x0214DDBC per player FUN_0215911C(chara, 1) and (chara, 0), +0xF5 = 0, FUN_0215B460; the world task
    /// sleeps (FUN_020314C0); comic deck +0x1912 = 0; Wi-Fi pause off (FUN_0214F6AC).</summary>
    void FreezeForEnd();
    /// <summary>FUN_02154468(window, 0).</summary>
    void WindowOff();
    /// <summary>FUN_0214DEEC: FUN_02086BD4() &amp;&amp; FUN_02086C4C() (communication error).</summary>
    bool CommError();
    /// <summary>FUN_0214DFFC: destroy everything in reverse.</summary>
    void Cleanup();
    /// <summary>FUN_02087724() == 2 (watching a wireless battle).</summary>
    bool Watching { get; }
    /// <summary>FUN_02152078(player): the camera target.</summary>
    void CameraTarget(int player);
    /// <summary>The frame count of the demo sprite's motion: FUN_02153354 plays motion id resource + cell
    /// (FUN_02023894) from the row's archive (0x0217104C row: name pointer 0x02171DC8 for kinds 0/1, 0x02171DB8 for
    /// kind 2, mounted by thunk_FUN_02010254), and the motion-end event (FUN_02027834(task, 1, callback)) runs
    /// 0x02153454 / 0x02153550. So this is the ALMT motion's length (+4 u16) of that id.</summary>
    int DemoMotionFrames(int resource);
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
}

/// <summary>The start ("battle/get.aar") and end ("battle/set.aar") demo FUN_02153108(kind) with its flags:
/// 0x0217296D <see cref="Ready"/> (the battle may begin), 0x0217296C <see cref="Done"/> (motion ended), 0x02172970
/// the frame counter. Kind 0 = start, 1 = start after a draw (two sprites: row 1 with SE 0x7A/5, then row 0's
/// resource with SE 0x7A/0, 0x02153454), 2 = end. The 12 scrolling banner sprites (0x02153570 / 0x021536D8) are
/// drawing only.</summary>
public sealed class BattleDemo
{
    private readonly BattleRuleTables _t;
    private readonly IBattleFlowHost _host;
    private readonly Func<int> _exitCode;
    private int _left;
    private bool _counting, _alive, _secondStage;

    public bool Ready { get; private set; }
    public bool Done { get; private set; }
    public int Counter { get; private set; }
    public int Kind { get; private set; }
    public int Generation { get; private set; }
    /// <summary>The sprite shown (resource + cell), or −1.</summary>
    public int Sprite { get; private set; } = -1;

    public BattleDemo(BattleRuleTables t, IBattleFlowHost host, Func<int> exitCode)
    {
        _t = t; _host = host; _exitCode = exitCode;
    }

    /// <summary>The length of demo motion <paramref name="id"/> (resource + cell) in a mounted demo archive
    /// (<see cref="IBattleFlowHost.DemoMotionFrames"/>): the ALMT motion's +4 u16 from the archive's motion sets; −1 when
    /// no mounted motion set has it.</summary>
    public static int MotionFrames(Jus.Game.Assets.AlarArchive archive, int id)
    {
        foreach (var e in archive.Entries)
        {
            if (e.Kind != (byte)'A') continue;
            var set = new Jus.Game.Assets.AlmtMotionSet(archive.Read(e));
            if (set.Motions.FirstOrDefault(m => m.Id == id) is { } m) return m.Length;
        }
        return -1;
    }

    /// <summary>FUN_02153108(kind).</summary>
    public void Start(int kind)
    {
        Ready = Done = false;
        Kind = kind;
        Generation++;
        Counter = 0;
        var row = _t.Demo[kind];
        Show(row.Resource + row.Cell);
        _secondStage = kind == 1;
        _counting = kind != 1;                                       // 0x02153428 does not count
        if (kind == 1) _host.PlaySe(0x7A, 5);
        else if (row.Se != -1) _host.PlaySe(0x7A, row.Se);
    }

    private void Show(int sprite)
    {
        Sprite = sprite;
        _left = _host.DemoMotionFrames(sprite);
        _alive = true;
    }

    /// <summary>One frame of the demo sprite task.</summary>
    public void Update()
    {
        if (!_alive) return;
        if (_counting && !Ready)                                     // 0x021534EC
        {
            bool over = Counter > 0x70;
            Counter++;
            if (over) Ready = true;
        }
        if (_exitCode() == 1)                                        // quit: destroy (0x02153428 / 0x021534EC)
        {
            if (_counting) Ready = true;
            _alive = false; Sprite = -1;
            return;
        }
        if (--_left > 0) return;
        if (_secondStage)                                            // 0x02153454
        {
            _secondStage = false;
            _counting = true;
            Show(0x510100);                                          // FUN_02153354(0x510100, 0, 0x80, 0x58): a literal in 0x02153454
            _host.PlaySe(0x7A, 0);
            return;
        }
        Counter = 0x70; Ready = true; Done = true;                   // 0x02153550
        _alive = false; Sprite = -1;
    }
}

/// <summary>Battle_DemoKoCreate 0x021537E0 (work 0x24, "battle/ko.aar"): four player tags 0x530000 + i (y 0x20)
/// and the KO sprite 0x530004 at (0x80, 0x38). FUN_02153A18 shows them for 90 frames; the task 0x02153B44 counts
/// down and hides everything, then sets <see cref="Done"/> (+0x20). The task runs once at creation, so
/// <see cref="Done"/> is set after the first frame.</summary>
public sealed class BattleKoDemo
{
    /// <summary>+0x1C.</summary>
    public int Timer { get; private set; }
    /// <summary>+0x1E: tags shown.</summary>
    public int Shown { get; private set; }
    /// <summary>+0x20.</summary>
    public bool Done { get; private set; }
    private bool _awake = true;
    public bool KoVisible { get; private set; }
    public int Generation { get; private set; }
    public readonly bool[] TagVisible = new bool[4];
    /// <summary>Tag x positions in pixels.</summary>
    public readonly int[] TagX = new int[4];

    /// <summary>FUN_02153A18(demo, player): KO sprite restarts; a new player tag is added and the visible tags are
    /// laid out from x = 0x80 − 16·(shown before) in steps of 0x20 (u8); SE 0x7A/1.</summary>
    public void Show(int player, Action<int, int> se)
    {
        Done = false;
        _awake = true;
        Timer = 0x5A;
        Generation++;
        KoVisible = true;
        if (TagVisible[player]) return;                              // FUN_02152D30: tag node +0x10 bit 0x80 and bit 1 (the node was shown with vfunc 0xD8(1), as just below)
        TagVisible[player] = true;
        int x = (0x80 - Shown * 0x10) & 0xFF;
        Shown++;
        se(0x7A, 1);
        for (int i = 0; i < 4; i++)
            if (TagVisible[i]) { TagX[i] = x; x = (x + 0x20) & 0xFF; }
    }

    /// <summary>0x02153B44.</summary>
    public void Update()
    {
        if (!_awake) return;
        Timer--;
        if (Timer >= 0) return;
        KoVisible = false;
        Array.Clear(TagVisible);
        Shown = 0;
        _awake = false;
        Done = true;
    }
}

/// <summary>Battle.cpp's main task (Battle_Add 0x0214CD20, work 0x02172960) from the fade-in to the leave
/// function, with the hit-stop counter and the exit code. The original's tasks have the priorities pause 0x82000,
/// main 0x9A000, KO demo 0x9B000 (vfunc 0xA0); the task manager's run order is not read, the port runs them in
/// that (ascending) order.
///
/// States: fade-in 0x0214DAA4 / 0x0214DAC0 (kind 7, demo kind 1) / 0x0214DB94 (kind 5, no demo) → FUN_0214DADC;
/// start demo 0x0214DB20; pause wait 0x0214DB60; main 0x0214DBCC; KO 0x0214DDBC; end demo 0x0214DE64; end demo
/// wait 0x0214DEAC; end wait 0x0214DF64; fade out 0x0214DF88; fade wait 0x0214DFB0; cleanup 0x0214DFFC; leave
/// 0x0214E11C. The main update also runs while fading in and during the start demo (the rule check is still
/// FUN_02150F64 then).</summary>
public sealed class BattleFlow
{
    public enum State { FadeIn, StartDemo, PauseWait, Main, Ko, EndDemo, EndDemoWait, EndWait, FadeOut, FadeWait, Cleanup, Leave, Finished }

    private readonly IBattleFlowHost _host;
    private readonly int _kind;
    private int _sleep;
    private bool _endWaitEntered;

    public BattleRules Rules { get; }
    public BattlePause Pause { get; }
    public BattleDemo Demo { get; }
    public BattleKoDemo KoDemo { get; } = new();
    public State Current { get; private set; } = State.FadeIn;

    /// <summary>Work +0x164: 0 battle over (decided), 1 quit, 2 deck select, 3 retry, 4 draw (scene 12 again).</summary>
    public int ExitCode { get; private set; }
    /// <summary>0x020A0F10: the global frame counter (main .bss), +1 per main-task frame.</summary>
    public int FrameCounter { get; private set; }
    /// <summary>+0x168 hit-stop frames (s16), +0x16B mover mask, +0x16C first frame, +0x16D reset pending.</summary>
    public int HitStop { get; private set; }
    public int HitStopMask { get; private set; }
    private bool _hitStopFirst;
    private bool _hitStopReset;
    /// <summary>Work +0x158.</summary>
    public int PlayerCount { get; }
    /// <summary>ov06 0x02171AA0: the watched player.</summary>
    public int WatchTarget { get; private set; }

    public bool Finished => Current == State.Finished;

    public BattleFlow(int kind, int playerCount, BattleRules rules, BattlePause pause, BattleRuleTables tables, IBattleFlowHost host)
    {
        _kind = kind;
        PlayerCount = playerCount;
        Rules = rules;
        Pause = pause;
        _host = host;
        Demo = new BattleDemo(tables, host, () => ExitCode);
        rules.BattlePlayers = playerCount;
        pause.EndBattle = End;
    }

    /// <summary>FUN_0214E22C(frames, player): a hit-stop of <paramref name="frames"/>; <paramref name="player"/>
    /// keeps moving, and the top display's +0x8F8 = 6 (<see cref="IBattleFlowHost.HitStopDisplay"/>).</summary>
    public void StartHitStop(int frames, int player)
    {
        HitStop = (short)frames;
        HitStopMask |= 1 << player;
        _hitStopFirst = true;
        _hitStopReset = true;
        Rules.HitStopResetPending = true;
        _host.HitStopDisplay(6);                                             // FUN_0214E374(top display, 6)
    }

    /// <summary>The rule/demo part of the KO handler FUN_0215CE28 for <paramref name="victim"/>:
    /// <see cref="BattleRules.Ko"/>, then FUN_02153A18 (the KO demo) while the rules are active. Then, when the
    /// deck has no koma left, FUN_0215CCD4 → <see cref="BattleRules.Eliminate"/>. Returns the dropped points.</summary>
    public int PlayerKo(int victim, ReadOnlySpan<(int Attacker, int Bonus)> attackers, bool fell, bool hasKomaLeft,
        bool victimHit154C0 = false)
    {
        bool active = Rules.Active;
        int dropped = Rules.Ko(victim, attackers, fell, hasKomaLeft, victimHit154C0);
        if (active) KoDemo.Show(victim, _host.PlaySe);
        if (!hasKomaLeft) Rules.Eliminate(victim);
        return dropped;
    }

    /// <summary>FUN_0214E26C: cancel the hit-stop counter.</summary>
    public void CancelHitStop() { if (HitStop != 0) HitStop = 0; }

    /// <summary>The world of battle +0x140 sleeps for good: from the KO frame (0x0214DDBC) or <see cref="End"/>. It holds
    /// everything Battle_Add makes between its FUN_0214D95C and FUN_0214D998: characters, camera, stage, items, shots,
    /// markers, deck, HUD window (which therefore never slides out). Only the pause, KO demo and start / end demo objects
    /// are outside it.</summary>
    public bool WorldAsleep { get; private set; }

    /// <summary>FUN_0214DF14 with work +0x164 = <paramref name="code"/>: pause off, the main task wakes, the world
    /// sleeps, next state the end wait.</summary>
    public void End(int code)
    {
        ExitCode = code;
        Pause.Disable();
        WorldAsleep = true;                                                  // FUN_020314C0(world +0x140, 0x7FFFFFFF)
        Current = State.EndWait;
        _endWaitEntered = false;
    }

    /// <summary>One frame: pause task, main task, KO demo task, demo sprites.</summary>
    public void Update(InputState input)
    {
        if (Finished) return;
        UpdatePause(input);
        UpdateMain();
    }

    /// <summary>The pause task (Battle_PauseCreate 0x0214E388, priority 0x82000).</summary>
    public void UpdatePause(InputState input)
    {
        if (Finished) return;
        Pause.Update(input);
    }

    /// <summary>The battle main task (Battle_Add 0x0214CD20, priority 0x9A000; asleep while paused), the KO demo
    /// (Battle_DemoKoCreate 0x021537E0, priority 0x9B000) and the start/end demo widgets (their node priority is not
    /// read; they keep this place).</summary>
    public void UpdateMain()
    {
        if (Finished) return;
        if (!Pause.Paused) MainTask();
        KoDemo.Update();
        Demo.Update();
    }

    private void MainTask()
    {
        switch (Current)
        {
            case State.FadeIn:                                               // FUN_0214DADC / 0x0214DB94
                if (!_host.FadeStep()) { MainUpdate(); return; }
                _host.StartStageMusic();
                if (_kind == 5)
                {
                    Begin();
                    Pause.Enable();
                    Current = State.Main;
                    MainUpdate();
                    return;
                }
                _host.MarkerPulse(true);
                Demo.Start(_kind == 7 ? 1 : 0);                             // FUN_02153108; FUN_0215FAA8(0) is HUD
                Current = State.StartDemo;
                return;
            case State.StartDemo:                                            // 0x0214DB20
                if (Demo.Ready) { _host.MarkerPulse(false); Begin(); Current = State.PauseWait; }
                goto case State.PauseWait;
            case State.PauseWait:                                            // 0x0214DB60
                if (Demo.Done) { Pause.Enable(); Current = State.Main; }
                MainUpdate();
                return;
            case State.Main:
                MainUpdate();
                return;
            case State.Ko:                                                   // 0x0214DDBC
                FrameCounter++;
                _host.FreezeForEnd();
                WorldAsleep = true;                                          // 0x0214DE1C: FUN_020314C0(world +0x140, 0x7FFFFFFF)
                _host.PlaySe(0x7A, 6);
                Current = State.EndDemo;
                CommCheck();
                return;
            case State.EndDemo:                                              // 0x0214DE64
                FrameCounter++;
                if (Demo.Done && KoDemo.Done)
                {
                    Demo.Start(2);
                    Current = State.EndDemoWait;
                    CommCheck();
                }
                return;
            case State.EndDemoWait:                                          // 0x0214DEAC
                FrameCounter++;
                if (Demo.Done) { _host.WindowOff(); Current = State.EndWait; _endWaitEntered = false; }
                CommCheck();
                return;
            case State.EndWait:
                // 0x0214DF64: FUN_02026FD0(task, 0x14) = task vfunc 0x54 (FUN_02028230): the task sleeps and a wake
                // message (id 0x80020000) is queued with delay 0x14 (FUN_02028724 → FUN_0201B4D0). The task tick
                // FUN_020284C0 lowers every delay by 1 per frame while the head's delay ≠ 0 (FUN_0201B564 /
                // FUN_0201B544) and skips the sleeping update; when it reaches 0 the wake is popped (FUN_02028330) and
                // the loop runs the update in that same frame. Posted on frame F → 0x0214DF88 runs on F + 0x15, which is
                // what this state does (0x14 sleeping frames, then FadeOut on the next).
                if (!_endWaitEntered) { _endWaitEntered = true; FrameCounter++; _sleep = 0x14; return; }
                if (--_sleep > 0) return;
                Current = State.FadeOut;
                return;
            case State.FadeOut:                                              // 0x0214DF88
                FrameCounter++;
                _host.FadeOut();
                Current = State.FadeWait;
                return;
            case State.FadeWait:                                             // 0x0214DFB0
                FrameCounter++;
                if (!_host.FadeStep()) return;
                if (ExitCode == 0 && !Rules.Result()) ExitCode = 4;
                Current = State.Cleanup;
                return;
            case State.Cleanup:                                              // 0x0214DFFC
                _host.Cleanup();
                Current = State.Leave;
                return;
            case State.Leave:                                                // 0x0214E11C (director +8 = +0x164 is the scene's)
                Current = State.Finished;
                return;
        }
    }

    /// <summary>FUN_0214DA44: the battle begins (rules on via FUN_0214F91C).</summary>
    private void Begin()
    {
        _host.BattleBegin();
        Rules.Enable();
    }

    /// <summary>FUN_0214DBCC (Thumb, read from the overlay bytes).</summary>
    private void MainUpdate()
    {
        FrameCounter++;
        if (HitStop != 0)
        {
            if (_hitStopFirst)
            {
                _hitStopFirst = false;
                _host.EnterHitStop(HitStopMask);
                HitStopMask = 0;
            }
            HitStop = (short)(HitStop - 1);
        }
        else if (_hitStopReset)
        {
            _hitStopReset = false;
            Rules.HitStopResetPending = false;
            HitStop = 0; HitStopMask = 0; _hitStopFirst = false;
            _host.LeaveHitStop();
        }
        if (Rules.Check())                                                   // FUN_0214F948
        {
            Rules.Disable();                                                 // FUN_0214F938
            Pause.Disable();                                                 // FUN_0214E9E4
            Current = State.Ko;
        }
        CommCheck();
        if (_host.Watching)
        {
            int i = 0;
            while (i < Rules.Count && Rules.Rank[i] != 0) i++;
            if (i < Rules.Count && WatchTarget != i) WatchTarget = i;
            _host.CameraTarget(WatchTarget);
        }
    }

    /// <summary>FUN_0214DEEC.</summary>
    private void CommCheck()
    {
        if (_host.CommError()) End(1);
    }
}
