namespace Jus.Game.Net.Comm;

/// <summary>
/// The functions of overlay 10 (WiFiGame.cpp, the Wi-Fi session, <see cref="WiFiGame"/>) that the wrappers
/// 0x02086B00..0x02087800 call when a Wi-Fi session exists (FUN_0208C51C: the object at 0x0214CCF8). The
/// menu makes one and puts it into <see cref="CommSession.WiFi"/>.
/// <para>Two are left out: 0x0219B9CC and 0x0219BA00, the pad and pointer of a player that FUN_020875B0 and FUN_020875D8
/// read. The rollback session delivers the inputs in the port.</para>
/// </summary>
public interface IWiFiGame
{
    // ---- state ----

    /// <summary>0x0219A93C: the connection is closed (half of the error check FUN_02086C4C).</summary>
    bool IsClosed { get; }
    /// <summary>0x0219A884: object +0x34, an error was raised (the other half of FUN_02086C4C).</summary>
    bool HasError { get; }
    /// <summary>0x0219F818: who gets the messages (FUN_02086CAC).</summary>
    void SetWindow(ICommWindow? window);
    /// <summary>0x0219B4BC: machines in the group (FUN_02086D60 and FUN_02086D80; Wi-Fi has no watchers).</summary>
    int MemberCount { get; }
    /// <summary>0x0219B4B0: one bit per aid (FUN_02086DA0).</summary>
    int MemberMask { get; }
    /// <summary>0x0219AD0C (DWC's 0x02199DB4): the signal of the Internet connection, 0–3.</summary>
    int LinkLevel { get; }
    /// <summary>0x0219B634: this machine leads the group (FUN_020876F8 and the check before every setting).</summary>
    bool IsLeader { get; }
    /// <summary>0x0219B620: this machine's slot (FUN_020876AC).</summary>
    int LocalSlot { get; }
    /// <summary>0x0219CB14: the slot of an aid, or -1 (FUN_020876CC).</summary>
    int SlotOfAid(int aid);
    /// <summary>0x0219A484: 0 no session, 1 object +0x5C = 0, 2 object +0x5C ≠ 0 (FUN_02087770, FUN_0208779C).</summary>
    int Mode { get; }

    // ---- sending ----

    /// <summary>0x0219FFD8 (WiFi_SendPersonalData): a player record (FUN_02086E04).</summary>
    void SendRecord(ReadOnlySpan<byte> record, int slot);
    /// <summary>0x021A00D4: a deck (FUN_02086E38).</summary>
    void SendDeck(ReadOnlySpan<byte> deck, int slot);
    /// <summary>0x0219FCD8: <see cref="CommCode.Stage"/> (FUN_02086E6C).</summary>
    void SendStage(int stage);
    /// <summary>0x0219FD24: <see cref="CommCode.Rule"/> (FUN_02086EB0).</summary>
    void SendRule(int rule);
    /// <summary>0x0219FD70: <see cref="CommCode.Setting1C"/> (FUN_02086EF4).</summary>
    void SendSetting1C(int value);
    /// <summary>0x0219FDBC: <see cref="CommCode.Setting2B"/> (FUN_02086F38).</summary>
    void SendSetting2B(int value);
    /// <summary>0x0219FE08: <see cref="CommCode.Setting2C"/> (FUN_02086F7C).</summary>
    void SendSetting2C(int value);
    /// <summary>0x0219FE54: <see cref="CommCode.TeamFlag"/> (FUN_02086FC0).</summary>
    void SendTeamFlag(int value);
    /// <summary>0x0219FEA0: <see cref="CommCode.Team"/> (FUN_02087004).</summary>
    void SendTeam(int player, int team);
    /// <summary>0x0219FEF0: <see cref="CommCode.CpuCount"/> (FUN_02087054).</summary>
    void SendCpuCount(int count);
    /// <summary>0x0219FF3C: <see cref="CommCode.CpuLevel"/> (FUN_02087098).</summary>
    void SendCpuLevel(int player, int level);
    /// <summary>0x0219FF8C: <see cref="CommCode.Seed"/> (FUN_020870E8).</summary>
    void SendSeed(uint seed);
    /// <summary>0x0219F9E4: <see cref="CommCode.Ready"/> (FUN_0208712C).</summary>
    void SendReady(int slot);
    /// <summary>0x0219FA20: <see cref="CommCode.Proceed"/> (FUN_02087160).</summary>
    void SendProceed();
    /// <summary>0x0219FA60: <see cref="CommCode.Ending"/> (FUN_02087198).</summary>
    void SendEnding();
    /// <summary>0x0219F98C: <see cref="CommCode.EndRequest"/>, to the leader (FUN_020871D0).</summary>
    void SendEndRequest();
    /// <summary>0x021A0110: a message of a menu (FUN_02087214).</summary>
    void SendCustom(int id, ReadOnlySpan<byte> data);
    /// <summary>0x0219FBAC: the leader's message 0x105 (FUN_02087280).</summary>
    void SendMessage105();
    /// <summary>0x0219FB20: message 0x102 with the own slot (FUN_02087670).</summary>
    void SendMessage102();
    /// <summary>0x0219FAA0: <see cref="CommCode.SyncStart"/> (FUN_020872D4).</summary>
    void StartSync();
    /// <summary>0x0219FAE0: <see cref="CommCode.SyncStop"/> (FUN_0208730C).</summary>
    void StopSync();
    /// <summary>0x0219F8F0 (FUN_020871F4): only for the leader: <see cref="CommMessageId.Disconnected"/> to the window and
    /// FUN_02088260 (<see cref="CommSession.SetDisconnected"/>).</summary>
    void Leave();

    // ---- for the battle's rollback session (the port's own) ----

    /// <summary>The group's datagrams, by aid.</summary>
    IRollbackLink? Link { get; }
    /// <summary>A number all machines of the group share.</summary>
    uint GroupId { get; }
    /// <summary>The last seed sent or received (<see cref="SendSeed"/>).</summary>
    uint Seed { get; }
    /// <summary>The rollback session has failed: from now on <see cref="HasError"/> is true.</summary>
    void SyncFailed(string why);
    /// <summary>End the connection to one machine (FUN_02176754).</summary>
    void CloseConnection(int aid);

    // ---- voice chat ----

    /// <summary>0x0219DC5C: start the voice chat where the group's kind has one (FUN_02087250).</summary>
    void StartVoice();
    /// <summary>0x0219DD5C: stop it and wait until it has stopped (FUN_02087268).</summary>
    void StopVoice();
    /// <summary>0x0219DDA4: the same, when FUN_0219DD30 allows it (FUN_02087298).</summary>
    void StopVoiceIfDone();
    /// <summary>0x0219BD38: the player's voice state, 0 = silent (FUN_020872B0).</summary>
    int VoiceOf(int player);

    // ---- group ----

    /// <summary>0x0219B1C4: bit 1 of the matching data's byte +0x35, which is then sent to the group; set by the leader in
    /// FUN_02087600, cleared in FUN_02087628.</summary>
    void SetMatchingFlag(bool on);
    /// <summary>0x0219CD24: true when a member is gone; the function then starts regrouping (FUN_02087654).</summary>
    bool CheckMembers();
    /// <summary>0x0219A8E0: object +0x35, machines are gone and the others were told (0x02086A14).</summary>
    bool GroupClosed { get; }
    /// <summary>0x0219A920: clear it.</summary>
    void ClearGroupClosed();
    /// <summary>0x0219D794: somebody else is about to join (CommWrapNewComer).</summary>
    bool MoreAreComing { get; }
    /// <summary>0x0219CD00: note today's date for a friend who has joined (0x021699C4).</summary>
    void DateFriend(int player);
    /// <summary>0x0219A354: the friend list index of a player, or -1 (FUN_0208779C).</summary>
    int FriendOf(int player);
    /// <summary>0x021A28A8: count a battle against a friend and, with <paramref name="won"/>, a win (FUN_0208779C passes both
    /// ranks along).</summary>
    void CountFriendBattle(int friend, bool won, int theirRank, int ownRank);

    // ---- input exchange (0x02087348, 0x02087360, the barrier FUN_02087390) ----

    /// <summary>0x0219B75C: byte +0x8A1 of the input exchange = 1 (FUN_02087348, called by ov06 0x0214F660 / 0x0214F6AC).</summary>
    void SetExchange8A1();
    /// <summary>0x0219B788: the same byte = 0 (FUN_02087360, called by ov06 0x0214F7AC).</summary>
    void ClearExchange8A1();
    /// <summary>0x0219B728: the barrier has to start again. The original returns 0 always.</summary>
    bool BarrierRestart { get; }
    /// <summary>0x0219B70C: object +0x5F; the barrier waits for 5.</summary>
    int SyncState { get; }
    /// <summary>0x0219B7E0: bytes +1 and +0x28 of the input exchange. The barrier halts it with (1, -1), then at a frame
    /// with (1, <see cref="BarrierFrame"/>), and releases it with (0, -1).</summary>
    void HoldSync(bool on, int frame);
    /// <summary>0x0219B814: the exchange is held and its frame +0x18 is the one asked for (any, when that is -1).</summary>
    bool SyncHeld { get; }
    /// <summary>0x0219B840: the exchange's frame +0x18.</summary>
    int SyncFrame { get; }
    /// <summary>0x0219D984: clear the barrier's data (the frames +0x1C30 = -1, the arrivals +0x1C38 = 0).</summary>
    void BarrierClear();
    /// <summary>0x0219D9C8: store this machine's frame and send it to everybody.</summary>
    void BarrierSendFrame(int frame);
    /// <summary>0x0219DA2C: everybody's frame has arrived.</summary>
    bool BarrierFramesArrived { get; }
    /// <summary>0x0219DA90: the latest of those frames.</summary>
    int BarrierFrame { get; }
    /// <summary>0x0219DB00: tell everybody that this machine has reached the frame.</summary>
    void BarrierSendDone();
    /// <summary>0x0219DB44: everybody has reached it.</summary>
    bool BarrierDone { get; }
}
