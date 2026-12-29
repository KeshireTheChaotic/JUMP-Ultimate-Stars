using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Net.Comm;

/// <summary>
/// The loading icon of CommWrap.cpp (object 0x0214BE20, <c>common/loading.aar</c>): shown while any battle loads and, on
/// Wi-Fi, while a battle waits for the other machines (<see cref="NetBattle"/>). Like the signal icon beside it, it is drawn
/// in front of everything (priority 0x1000) and always on the top screen (FUN_020881F8 makes it anew when the screens are
/// swapped).
///
/// <para>Place (FUN_020880AC): (0xF7, 0xB7), or (0xE7, 0xB7) when the signal icon exists.</para>
///
/// <para>Picture: motion 0xC00300 is a turning ring. For loading (FUN_02087F58) it is motion 0xC00301, one picture whose colours
/// 3–6 the vblank callback FUN_02087FF0 turns by one every 8 vblanks, because the CPU has no time for motions then. The
/// port shows it only for the two frames before the battle is built and for the time that takes, in which it draws
/// nothing; so the colours never get to turn and FUN_02087FF0 is left out.</para>
/// </summary>
[SharedInSnapshots]
public sealed class CommWrapLoading
{
    private const int Turning = 0xC00300, WhileLoading = 0xC00301, Half = 8;

    private readonly JusGame _game;
    private SpriteActor? _icon;                                                       // +4
    private bool _visible;                                                            // +0xA
    private DsSurface? _behind;
    private bool _kept;                                                              // the picture under the icon

    internal CommWrapLoading(JusGame game) => _game = game;

    /// <summary>+0xA, FUN_02087F48; the icon task FUN_02088064 passes it on to the widget.</summary>
    public bool Visible
    {
        get => _visible && _icon is not null;
        set
        {
            if (value != _visible) _kept = false;
            _visible = value;
        }
    }

    public (int X, int Y) Position => _icon is { } i ? (i.X, i.Y) : default;
    public int Motion => _icon?.MotionId ?? 0;

    /// <summary>CommWrap_Loading_Create 0x02087E48, then FUN_02087F58 (loading) and FUN_02087F48(1), as Battle_Add begins.</summary>
    internal void BeginLoad(bool antenna)
    {
        Remove();
        var files = new ResourceManager(_game.Platform.Assets);
        try { files.Mount("common/loading.aar"); }
        catch (IOException e)
        {
            _game.Platform.Log($"communication: no loading icon ({e.Message})");
            return;
        }
        _icon = new SpriteActor(new DstxBank(files.Read(Turning, (byte)'@')), new AlmtMotionSet(files.Read(Turning, (byte)'A')), WhileLoading)
        {
            X = antenna ? 0xE7 : 0xF7, Y = 0xB7,
        };
        Visible = true;
    }

    /// <summary>FUN_02087F48(0) and FUN_02087FB8, as Battle_Add ends.</summary>
    internal void EndLoad()
    {
        Visible = false;
        _icon?.SetMotion(Turning);
    }

    /// <summary>FUN_02087ED0 (the battle's end FUN_0214E11C).</summary>
    internal void Remove()
    {
        Visible = false;
        _icon = null;
    }

    /// <summary>Draw it over a picture that stays as it is while the icon is visible: the scene below is not drawn again
    /// while it loads or waits, so what the icon covered is put back first.</summary>
    internal void Draw(IScreen top)
    {
        if (!Visible || _icon is not { } icon) return;
        int left = icon.X - Half, y0 = icon.Y - Half, width = Math.Min(2 * Half, IScreen.Width - left), height = Math.Min(2 * Half, IScreen.Height - y0);
        _behind ??= new();
        if (!_kept) Gfx.MergeRect(_behind, top, left, y0, left + width, y0 + height, MergeMode.Copy);
        else Gfx.MergeRect(top, _behind, left, y0, left + width, y0 + height, MergeMode.Copy);
        _kept = true;
        icon.Draw(top);
        icon.Update();
    }
}
