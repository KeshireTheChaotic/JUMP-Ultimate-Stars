using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// The J Quiz battle (scene 40, started from a group in the communication menu): rules (dispatch 5) → start (6) → questions
/// (7) → result (8) → rules. The screens are <see cref="JQuizRulesPage"/>, <see cref="JQuizStartPage"/> and
/// <see cref="JQuizBattleResultPage"/>.
/// <para>The questions, JQuizMainMultiPlay_Add 0x0215F194: 0x0215F938 lets the machines start together (the host's seed and
/// start signal), then the original runs the round in lockstep (it pauses its tasks while inputs are missing, 0x0215F100 /
/// 0x0215F14C). Here <see cref="JQuizBattleMain"/> runs under the rollback session instead. Not translated: the radio
/// strength icon (0x020879DC, 0x020879F8).</para>
/// </summary>
public sealed partial class JQuizScene : ICommWindow, IDisposable
{
    private JQuizPage? _page;
    private JQuizBattleMain? _battle;
    private NetPlay<JQuizBattleMain>? _play;
    private IEnumerator<int>? _battleTask;
    private int _players, _local;                                                     // common work +0x15, +0x14

    /// <summary>The rules, start or result screen that is shown.</summary>
    public JQuizPage? Page => _page;
    /// <summary>The questions of a battle.</summary>
    public JQuizBattleMain? Battle => _battle;
    public NetPlay<JQuizBattleMain>? Play => _play;

    /// <summary>JQuizCmn_BaseBG_Create 0x0214E204: info/bg in the quiz's colours.</summary>
    internal static TileBackground BaseBackground(ResourceManager resources)
    {
        var image = DsigImage.Load(resources, "info/bg.dig");
        CommuMenuTopPage.ApplyNcl(image, resources.Read("jquiz/quiz_bg.ncl"));
        return new TileBackground(image, AltmMap.Load(resources, "info/bg.atm"));
    }

    private void ClearBattle()
    {
        _play?.Dispose();
        (_page, _battle, _play, _battleTask) = (null, null, null, null);
    }

    public void Dispose() => _play?.Dispose();

    private void UpdatePage()
    {
        var page = _page!;
        page.Update();
        if (!page.Finished) return;
        if (page is JQuizRulesPage rules) _round = rules.Round;
        _game.Platform.Sound.ReleaseSceneSoundData();                                 // FUN_0214FB48
        Dispatch(_mode == 1 && _game.Comm.Wrappers.HasError ? 0 : page.Next);
    }

    /// <summary>0x0215DA38.</summary>
    private void StartRules()
    {
        _sub = Sub.Rules;
        _game.PlayMusic(2, 0);                                                        // FUN_0214FC10
        var comm = _game.Comm.Wrappers;
        (_players, _local) = (comm.PlayerCount, comm.LocalSlot);
        var battle = _game.Globals.Battle.Raw;
        BitConverter.TryWriteBytes(battle.AsSpan(0), _players);                       // 0x020AFE90
        BitConverter.TryWriteBytes(battle.AsSpan(4), _players);
        BitConverter.TryWriteBytes(battle.AsSpan(8), _local);
        _roundLength = JQuizRulesPage.RoundLength;
        _page = new JQuizRulesPage(_game, _tables, _players, () => JQuizRandom.ShuffleCore(_rng, _data, _game.Globals.Save.Image.Data, _roundLength));
    }

    /// <summary>0x02153188.</summary>
    private void StartBattleStart()
    {
        _sub = Sub.Start;
        _page = new JQuizStartPage(_game, next: 7, plate: 1, motion: 4, message: 0x76, group: true);
    }

    /// <summary>0x0215F194.</summary>
    private void StartBattleMain()
    {
        _sub = Sub.Main;
        _battle = new JQuizBattleMain(_game, _data, _tables, new JQuizWriter(_resources, _game.Platform.Assets), _round, _players, _local, SecretEnabled);
        _game.Comm.Wrappers.SetWindow(this);
        _battleTask = BattleTask().GetEnumerator();
        FadeIn();
    }

    private void UpdateBattle()
    {
        if (_fadingIn && _game.Fade.Step()) _fadingIn = false;
        var comm = _game.Comm;
        if (comm.IsDisconnected)                                                      // 0x0216031C
        {
            comm.ClearDisconnected();
            comm.Wrappers.RaiseError();
            GroupLost();
        }
        if (!_closing) _battleTask!.MoveNext();
        if (_play is { Finished: false } play) play.Update();
        else
        {
            _battle!.Animate();
            _battle.Draw();
        }
        UpdateClose();
    }

    /// <summary>The questions stop at once: the network play notices the error itself, before it the scene ends here.</summary>
    private void GroupLost() { if (_play is null && !_closing) Close(0); }

    private IEnumerable<int> BattleTask()
    {
        var comm = _game.Comm.Wrappers;
        while (_fadingIn) yield return 0;
        if (comm.IsHost)                                                              // 0x0215F938
        {
            comm.SendSeed(_rng.Next());
            comm.SendProceed();
            comm.StartSync();
        }
        else while (!_game.Comm.MayProceed) yield return 0;
        _game.Comm.ClearProceed();
        comm.BeginBarrier();
        while (!comm.StepBarrier()) yield return 0;
        var battle = _battle!;
        _play = new(_game, "quiz battle", () => battle);
        while (!_play.Finished) yield return 0;
        if (comm.HasError) { Close(0); yield break; }
        comm.StopSync();                                                              // 0x02160210
        for (int i = 0; i < 4; i++) yield return 0;
        var stage = _game.Globals.Stage.Raw;                                          // FUN_0214F808
        for (int p = 0; p < _players; p++)
        {
            BitConverter.TryWriteBytes(stage.AsSpan(0x16 + 2 * p), (ushort)battle.ScoreOf(p));
            stage[0x0A + p] = (byte)Enumerable.Range(0, _players).Count(q => battle.ScoreOf(q) > battle.ScoreOf(p));
        }
        TotalTime = battle.TotalTime;
        Close(8);
    }

    /// <summary>0x0216035C.</summary>
    public void OnCommMessage(CommMessage message) { if (message.Id == CommMessageId.Error) GroupLost(); }

    /// <summary>0x0215CF24.</summary>
    private void StartBattleResult()
    {
        _sub = Sub.Result;
        var stage = _game.Globals.Stage;
        Array.Clear(_jpowerSlots);                                                    // FUN_0214F9F0 with more than one player
        _jpowerSlots[0] = _jpowerSlots[1] = _jpowerSlots[2] = stage.Raw[0x16 + 2 * _local] * 5;
        ResultWin = stage.S8(0x0A + _local) == 0;
        _game.PlayMusic(ResultWin ? 0x30 : 0x31, 0);                                  // FUN_0214FC34
        _page = new JQuizBattleResultPage(_game, _tables, _local, _jpowerSlots, AddJPowerToRecord);
    }
}
