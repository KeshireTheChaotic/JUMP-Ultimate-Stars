using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Net.Comm;

/// <summary>
/// The signal strength icon of CommWrap.cpp (object 0x0214BE24): <c>common/antenna.aar</c> while a wireless session is open
/// (FUN_02087968, called by CommInit), <c>common/antenna_wifi.aar</c> during a Wi-Fi one (FUN_02087974, called by
/// 0x021665B8). It belongs to no scene and lies in front of all of them (draw priority 0x1000).
///
/// <para>Place: (0xF7, 0xB7) on the engine that drives the top screen. The icon's task looks after every frame whether the
/// screens have been swapped (FUN_02087DE0 with FUN_0204327C, POWCNT1 bit 15) and then makes the icon anew on the other engine,
/// so it never leaves the top screen. FUN_020879DC puts it at a place of the caller's on a fixed engine; its only caller is the
/// J Quiz battle (0x0215F5A4, the main engine, on the top screen there too).</para>
///
/// <para>Picture: motion 0xC00100 + level, 0–3, asked for every frame (task 0x02087A14): WM_GetLinkLevel FUN_020587F4 or, on
/// Wi-Fi, DWC's FUN_02199DB4. Both grade the DS's radio, which the port does not have; see
/// <see cref="ICommNetwork.LinkLevel"/> for what it shows instead.</para>
///
/// <para>Not here: the microphone beside it (<c>common/voice_icon.aar</c>, FUN_02087CB0). Its task 0x02087A78 shows it only
/// while a voice chat runs (0x0219BCE8), which the port never has.</para>
/// </summary>
[SharedInSnapshots]
public sealed class CommWrapAntenna
{
    private const int Resource = 0xC00100, DefaultX = 0xF7, DefaultY = 0xB7;

    private readonly JusGame _game;
    private readonly CommSession _s;
    private SpriteActor? _icon;                                                       // +0x10

    internal CommWrapAntenna(JusGame game, CommSession session) => (_game, _s) = (game, session);

    /// <summary>0x0214BE24 is not 0.</summary>
    public bool Shown => _icon is not null;
    /// <summary>+4: the level shown.</summary>
    public int Level { get; private set; }
    /// <summary>+0: the Wi-Fi picture.</summary>
    public bool IsWiFi { get; private set; }
    public (int X, int Y) Position => _icon is { } i ? (i.X, i.Y) : default;

    /// <summary>CommWrapAntenna_Create 0x020878AC.</summary>
    internal void Create(bool wifi)
    {
        Remove();
        IsWiFi = wifi;
        Level = 0;
        var files = new ResourceManager(_game.Platform.Assets);
        try { files.Mount(wifi ? "Common/antenna_wifi.aar" : "Common/antenna.aar"); }
        catch (IOException e)
        {
            _game.Platform.Log($"communication: no signal icon ({e.Message})");
            return;
        }
        _icon = new SpriteActor(new DstxBank(files.Read(Resource, (byte)'@')), new AlmtMotionSet(files.Read(Resource, (byte)'A')), Resource);
        ResetPosition();
    }

    /// <summary>FUN_02087980.</summary>
    internal void Remove() => _icon = null;

    /// <summary>FUN_020879DC with the main engine.</summary>
    public void MoveTo(int x, int y)
    {
        if (_icon is { } i) (i.X, i.Y) = (x, y);
    }

    /// <summary>FUN_020879F8.</summary>
    public void ResetPosition() => MoveTo(DefaultX, DefaultY);

    /// <summary>Task 0x02087A14.</summary>
    public void Update()
    {
        if (_icon is not { } icon) return;
        int level = _s.WiFi?.LinkLevel ?? _s.LinkLevel;
        if (level == Level) return;
        Level = level;
        icon.SetMotion(Resource + level);
    }

    internal void Draw(IScreen top) => _icon?.Draw(top);
}
