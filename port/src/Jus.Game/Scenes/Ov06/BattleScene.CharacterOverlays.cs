using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private sealed class StatusIcon(SpriteWidget widget)
    {
        public SpriteWidget Widget { get; } = widget;
        public int Generation { get; set; }
    }

    private readonly Stage _statusIconStage = new();
    private StatusIcon?[,]? _statusIcons;

    private void InitStatusIcons()
    {
        if (_statusTables is null) return;
        try
        {
            var res = new ResourceManager(_game.Platform.Assets);
            res.Mount("battle/status_icon.aar");                                    // FUN_02153BC8
            var bank = new DstxBank(res.Read(0x2FD000, (byte)'@'), id => res.Read(id, (byte)'B'));
            var motions = new AlmtMotionSet(res.Read(0x2FD000, (byte)'A'));
            _statusIcons = new StatusIcon?[_fighters.Length, 2];
            for (int i = 0; i < _fighters.Length; i++)
                if (_fighters[i]?.Chara is not null)
                    for (int j = 0; j < 2; j++)
                        _statusIcons[i, j] = new(_statusIconStage.Add(new SpriteWidget(bank, motions, 0x2FD003)
                            { Visible = false, DrawPrio = 0x4C000 }));              // FUN_021586D0
        }
        catch (FileNotFoundException) { _game.Platform.Log("Battle: battle/status_icon.aar missing"); }
    }

    /// <summary>The status icon widget's group: 1 &lt;&lt; its player (FUN_021586D0); null for other widgets.</summary>
    private uint? StatusIconGroup(Widget w)
    {
        if (_statusIcons is null) return null;
        for (int i = 0; i < _statusIcons.GetLength(0); i++)
            for (int j = 0; j < 2; j++)
                if (ReferenceEquals(_statusIcons[i, j]?.Widget, w)) return 1u << i;
        return null;
    }

    private void StepStatusIcons()
    {
        if (_statusIcons is null) return;
        for (int i = 0; i < _fighters.Length; i++)
        {
            if (_fighters[i] is not { Chara: { } chara } fighter) continue;
            var (x, y) = ToScreen(fighter.X >> 8, fighter.Y >> 8);
            for (int j = 0; j < 2; j++)
            {
                if (_statusIcons[i, j] is not { } icon) continue;
                var slot = chara.StatusSlots[j];
                var widget = icon.Widget;
                widget.Visible = slot.IconMotion >= 0;
                if (widget.Visible && icon.Generation != slot.IconGeneration)
                {
                    icon.Generation = slot.IconGeneration;
                    widget.SetMotion(slot.IconMotion);
                }
                widget.Asleep = !_hitStop.Runs(1u << i);                            // group 1 << player (FUN_021586D0)
                if (widget.Asleep) continue;                                        // the tasks FUN_02159A60 / AF4 too
                int offset = chara.StatusSlots[1 - j].Id != 0 ? (j == 0 ? -8 : 8) : 0;
                widget.X = (x + offset) << 12;                                      // FUN_02159A60 / FUN_02159AF4
                widget.Y = (y - 0x40) << 12;
            }
        }
        _statusIconStage.Update();
    }

    private sealed class CharaPursuer(byte[] records)
    {
        public readonly Widget Order = new() { DrawPrio = 0x8B000, Visible = false };
        public IBattleObjNode? Node;
        public int Idle = -1, Moving = -1, Current = -1;
        public int X, Y, PreviousX, OffsetX, OffsetY;
        public bool Snap = true, Awake, Flip;

        public int Motion(int index)
        {
            if ((uint)index >= (uint)(records.Length / 8)) return -1;
            return BinaryPrimitives.ReadInt32LittleEndian(records.AsSpan(index * 8));
        }
    }

    private readonly Dictionary<Fighter, CharaPursuer> _pursuers = [];
    private readonly Dictionary<string, byte[]> _pursuerFiles = [];
    private BattleShotNodeLookup? _pursuerMotions;

    private void AttachPursuer(Fighter fighter)
    {
        string name = Path.GetFileNameWithoutExtension(fighter.Archive);
        if (!_pursuerFiles.TryGetValue(name, out var bytes))
        {
            try { bytes = _res.Read($"chr/effect/{name}.bin"); }
            catch (FileNotFoundException) { bytes = []; }
            _pursuerFiles.Add(name, bytes);
        }
        var state = new CharaPursuer(bytes);                                        // 0x02161608 / 0x02161758
        _pursuers[fighter] = state;
        fighter.Notes.Note += note =>
        {
            if (!BattleNoteCommands.TryRead(note, out int cmd, out int arg)) return;
            if (cmd == 0xD)                                                       // FUN_021617A0
            {
                int idle = state.Motion((ushort)arg), moving = state.Motion((ushort)note.S16(6));
                if (state.Idle != idle || state.Moving != moving) state.Awake = true;
                state.Idle = idle;
                state.Moving = moving;
            }
            else if (cmd == 0xE)                                                  // FUN_0216186C
            {
                state.OffsetX = (short)arg;
                state.OffsetY = note.S16(6);
                if (note.S16(8) != 0) state.Snap = true;
            }
        };
    }

    /// <summary>FUN_02161888(pursuer), after FUN_02157024 in the KO states 0x0215C488 / 0x0215C5D4 / 0x0215C824: +0x28 = 1
    /// (the next step snaps to the character) and the drawable's flip = the character's (FUN_021618C8, vfunc 0x5C).</summary>
    private void SnapPursuer(int player)
    {
        if (_fighters.ElementAtOrDefault(player) is not { } fighter || !_pursuers.TryGetValue(fighter, out var state)) return;
        state.Snap = true;
        state.Flip = fighter.FacingLeft;
        state.Node?.SetFacing(state.Flip);
    }

    private void StepPursuer(Fighter fighter)
    {
        if (!_pursuers.TryGetValue(fighter, out var state) || !state.Awake) return;
        int offsetX = fighter.FacingLeft ? -state.OffsetX : state.OffsetX;
        int x = fighter.Move.X + offsetX * 0x100;
        int y = fighter.Move.Y + state.OffsetY * 0x100;
        int dx = (x - state.X) / 4, dy = (y - state.Y) / 4;
        // FUN_021618E4: the snap path keeps the source offset in the registers used to choose a motion.
        if (state.Snap)
        {
            state.Snap = false;
            state.X = state.PreviousX = x;
            state.Y = y;
            dx = offsetX;
            dy = state.OffsetY;
        }
        else if (Math.Abs(dx) < 0x100 && Math.Abs(dy) < 0x100)
        {
            state.X = x;
            state.Y = y;
            state.Flip = fighter.FacingLeft;
        }
        else
        {
            state.X += Math.Clamp(dx, -0x400, 0x400);
            state.Y += Math.Clamp(dy, -0x400, 0x400);
            if (Math.Abs(state.X - state.PreviousX) > 0x100)
            {
                state.Flip = state.X < state.PreviousX;
                state.PreviousX = state.X;
            }
        }
        bool idle = dx == 0 && dy == 0;
        if (idle) state.Flip = fighter.FacingLeft;
        int motion = idle ? state.Idle : state.Moving;
        if (state.Current != motion)
        {
            state.Current = motion;
            _pursuerMotions ??= new BattleShotNodeLookup(_res);
            state.Node = motion < 0 ? null : _pursuerMotions.BindMotion(motion);
            state.Order.Visible = state.Node is not null;
        }
        state.Node?.SetFacing(state.Flip);
        state.Node?.StepMotion();
    }
}
