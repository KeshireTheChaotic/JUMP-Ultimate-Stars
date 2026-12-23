using System.Runtime.CompilerServices;
using Jus.Game.Net;

namespace Jus.Game.Scenes.Ov06;

/// <summary>The battle between several machines: every player's devices come from <see cref="NetInput"/> instead of the
/// console's pad (Battle_Add 0x0214CD20: FUN_020875B0 / FUN_020875D8 when FUN_02086BD4 ≠ 0). The exchange itself is
/// rollback netcode (<see cref="RollbackSession"/>), not the original's lockstep.</summary>
public sealed partial class BattleScene : INetScene
{
    private InputState[]? _net;                  // the players' pad and pointer devices (DAT_0214BEBC / DAT_0214BEAC)

    /// <summary>FUN_02086C4C: the communication has failed; the battle ends with code 1 (FUN_0214DEEC).</summary>
    public bool CommunicationError { get; set; }

    /// <summary>One frame with every player's input.</summary>
    public void RunNetFrame(ReadOnlySpan<NetInput> inputs, bool draw)
    {
        if (Finished) return;
        _net ??= new InputState[_setup.PlayerCount];
        for (int i = 0; i < _net.Length && i < inputs.Length; i++) _net[i] = inputs[i].After(_net[i]);
        RunFrame(_setup.LocalPlayer < _net.Length ? _net[_setup.LocalPlayer] : default, draw);
    }

    /// <summary>A hash of what the players act on: move objects, characters, decks, rules and the random generator. Nothing
    /// that depends on the local player (camera, HUD, statistics) is in it, so all machines of a battle must agree.</summary>
    public ulong SyncHash()
    {
        ulong h = 0xCBF29CE484222325;
        Add(ref h, _game.BattleRandom.StateWord);
        foreach (var m in _moves.Objects)
        {
            Add(ref h, m.X);
            Add(ref h, m.Y);
            Add(ref h, m.Vx << 16 ^ (ushort)m.Vy);
            Add(ref h, m.Flags);
        }
        foreach (var f in _fighters)
        {
            if (f is null) continue;
            Add(ref h, f.Sprite.MotionId);
            Add(ref h, f.Sprite.Frame);
            Add(ref h, f.Contact);
            Add(ref h, f.FacingLeft ? 1 : 0);
            if (f.Chara is { } c)
            {
                Add(ref h, c.Slot.Id);
                Add(ref h, c.Input.Bits);
                Add(ref h, c.Status0 << 16 ^ (ushort)c.Status1);
            }
        }
        foreach (var d in _decks)
        {
            if (d is null) continue;
            Add(ref h, d.Gauge);
            Add(ref h, d.GaugeLevel);
            Add(ref h, d.Current?.Index ?? -1);
            foreach (var k in d.Nodes)
            {
                Add(ref h, k.Hp);
                Add(ref h, k.Flags);
            }
        }
        if (_flow is { } flow)
        {
            Add(ref h, (int)flow.Current);
            Add(ref h, flow.Rules.Time);
            foreach (int r in flow.Rules.Rank) Add(ref h, r);
        }
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Add(ref ulong h, long v)
    {
        h = (h ^ (ulong)v) * 0x9E3779B97F4A7C15;
        h ^= h >> 29;
    }
}
