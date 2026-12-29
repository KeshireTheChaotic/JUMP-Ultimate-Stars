using System.Diagnostics;
using System.Runtime.InteropServices;
using Jus.Game;

namespace Jus.Host;

/// <summary>Native Windows host: a Win32 window showing both screens (top above bottom),
/// keyboard/mouse input, the save file, and the frame loop at the original refresh rate.
///
/// Usage: JUS.exe [--frames N] [--press "A@30,Right@40,..."] [--snapshot dir]
///   --data dir    extracted game data (otherwise Data beside the executable, else JUS_DATA_ROOT); no ROM needed;
///   --rom path    explicitly use a ROM instead; --save-seed path seeds the first local save.
///   --mute        no audio output (scripted --frames runs are always silent).
///   --scale N     initial window size N x (256x384); --fullscreen / --windowed (F11 or Alt+Enter toggles).
///   Settings: %LOCALAPPDATA%\JUS\jus.json (created on first run; see <see cref="HostConfig"/>); the
///   command line overrides it, and scripted --frames runs ignore it.
///   --renderer vulkan|d3d12|gdi  presentation backend (default vulkan; falls back to GDI);
///   --draw gpu|cpu   where the pictures are made: the graphics card (default; not with gdi) or the processor;
///   --seed N      a fixed random seed and a clock that counts frames, so that scripted runs repeat exactly;
///   --present-capture file       with --frames: write the last presented frame as it is in the swap chain.
///   --resize "WxH@N,…"           set the client area to W x H at frame N (0x0 minimises), for testing.
///   --wifi-server s  the Wi-Fi server: empty = WiiLink WFC, dns:1.2.3.4 = another DNS server, else one address for all;
///   --player-name s  the player's name (up to 10 characters) in place of the one in the save;
///   --frames N     run N frames, then exit (for tests); --press injects buttons at given frames;
///   --snapshot     writes top.bmp/bottom.bmp of the last frame.</summary>
internal static class Program
{
    /// <summary>The original refresh rate (NDS LCD: 59.8261 Hz).</summary>
    private const double FrameSeconds = 1.0 / 59.8261;

    private static HostPlatform? _platform;
    private static IPresenter? _presenter;
    private static GameScreens? _screens;
    private static Win32.WndProc? _wndProc;       // kept alive for the native callback
    private static nint _hwnd;
    private static Exception? _stepError;
    private static Action? _step;                 // one turn of the frame loop, for the timer while the window is moved
    private static bool _quit;
    private static ControlsPanel? _controls;
    private static GdiScreen? _controlsTop, _controlsBottom;
    private static bool _scripted, _ignoreMouseUntilUp;

    [STAThread]
    private static int Main(string[] args)
    {
        Options opt;
        try { opt = Options.Parse(args); }
        catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            Win32.ShowError(0, $"Invalid command line: {ex.Message}");
            return 2;
        }
        _scripted = opt.Frames is not null;
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JUS");
        Directory.CreateDirectory(data);
        using var log = OpenLog(data);

        Action<string> logLine = msg => { log.WriteLine(msg); Debug.WriteLine(msg); };
        // Scripted runs stay reproducible: only their command line counts.
        if (!_scripted) opt = HostConfig.Load(Path.Combine(data, "jus.json"), createIfMissing: true, logLine).Apply(opt);
        if (_scripted) return Run(opt, data, logLine);
        try { return Run(opt, data, logLine); }
        catch (Exception ex)
        {
            logLine($"Fatal: {ex}");
            Win32.ShowError(_hwnd, $"JUS stopped because of an error:\n\n{ex.Message}\n\nDetails are in {Path.Combine(data, "jus.log")}.");
            return 1;
        }
    }

    /// <summary>jus.log; a second game on the same PC (to try a group) writes jus-2.log and so on.</summary>
    private static StreamWriter OpenLog(string data)
    {
        for (int i = 1; ; i++)
        {
            try { return new StreamWriter(Path.Combine(data, i == 1 ? "jus.log" : $"jus-{i}.log"), append: false) { AutoFlush = true }; }
            catch (IOException) when (i < 8) { }
        }
    }

    private static int Run(Options opt, string data, Action<string> logLine)
    {
        IAssetSource assets;
        try
        {
            assets = AssetSelection.Open(opt.Data, opt.Rom, Environment.GetEnvironmentVariable("JUS_DATA_ROOT"),
                AppContext.BaseDirectory, logLine);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            logLine($"{ex.Message} Use --data <extracted directory>, JUS_DATA_ROOT, or Data beside JUS.exe. --rom <path> selects ROM mode.");
            if (!_scripted)
                Win32.ShowError(0, $"The game data was not found.\n\n{ex.Message}\n\n" +
                    "Extract it from your own JUS.nds with \"jus extract Data <rom>\" and put the Data folder beside JUS.exe, " +
                    $"or set \"Data\" (or \"Rom\") in {Path.Combine(data, "jus.json")}.");
            return 2;
        }

        _hwnd = CreateWindow(opt.Scale ?? 2);
        if (opt.Fullscreen == true) Win32.SetFullscreen(_hwnd, true);
        nint dc = Win32.GetDC(_hwnd);
        using var controlsTop = new GdiScreen(dc);
        using var controlsBottom = new GdiScreen(dc);
        _controlsTop = controlsTop; _controlsBottom = controlsBottom;
        using var presenter = PresenterFactory.Create(opt.Renderer, _hwnd, logLine);
        _presenter = presenter;
        using var screens = new GameScreens(presenter, opt.Draw is not "cpu", dc, logLine);
        _screens = screens;
        Win32.ReleaseDC(_hwnd, dc);
        _controls = new ControlsPanel(Path.Combine(data, "controls.json"), logLine);
        var controller = new XInputController();
        bool controllerNeedsNeutral = true;

        string? seed = opt.SaveSeed ?? (opt.Rom is { } rom
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rom))!, "JUS.sav") : null);
        var save = new FileSave(opt.SavePath ?? Path.Combine(data, "JUS.sav"), seed, logLine);
        // native SDAT player on the default output device; scripted runs (--frames) and --mute stay silent
        using var sound = opt.Frames is null && !opt.Mute ? HostSound.TryCreate(assets, output: true, logLine) : null;
        _platform = new HostPlatform(screens.Top, screens.Bottom, save, assets, sound ?? (ISound)new LoggingSound(logLine), logLine) { OwnerName = opt.PlayerName, FrameClock = opt.Seed is not null };
        var game = new JusGame(_platform);
        if (opt.Seed is { } fixedSeed) game.BattleRandom.Seed(fixedSeed);
        // local wireless: other machines on the own network; nothing is opened before a communication menu asks for it
        using var lan = new Net.LanNetwork();
        game.Comm.Network = lan;
        var wifiServer = Net.Wfc.WfcServer.Parse(opt.WifiServer);
        game.WfcService = () => new Net.Wfc.WfcService(wifiServer) { Log = logLine };
        game.Director.SceneCreated += id => Win32.SetWindowText(_hwnd,
            id is { } s ? $"JUS - scene {(int)s:D2} {s} (F1: Controls)" : "JUS - saving (F1: Controls)");

        game.Start();

        Win32.timeBeginPeriod(1);
        try
        {
            var clock = Stopwatch.StartNew();
            double next = 0;
            long frames = 0;
            bool last = false;
            _step = Step;
            while (!_quit && !last)
            {
                while (Win32.PeekMessage(out var msg, 0, 0, 0, Win32.PM_REMOVE))
                {
                    if (msg.message == Win32.WM_QUIT) { _quit = true; break; }
                    Win32.TranslateMessage(msg);
                    Win32.DispatchMessage(msg);
                }
                if (_stepError is { } error) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
                if (!_quit) Step();
            }

            void Step()
            {
                if (_platform is null || _presenter is null || _controls is null) return;
                double now = clock.Elapsed.TotalSeconds;
                if (opt.Frames is null && now < next)
                {
                    if (next - now > 0.002) Thread.Sleep(1);
                    return;
                }
                next = Math.Max(next + FrameSeconds, now - FrameSeconds);   // don't spiral after a stall

                bool focused = !_scripted && Win32.GetForegroundWindow() == _hwnd;
                var physicalPad = _scripted ? new HashSet<ControllerButton>() : controller.Poll();
                if (!focused) controllerNeedsNeutral = true;
                if (focused && physicalPad.Count == 0) controllerNeedsNeutral = false;
                var panelPad = focused && !controllerNeedsNeutral ? physicalPad : new HashSet<ControllerButton>();
                bool wasOpen = _controls.Open;
                _controls.Poll(panelPad);
                if (wasOpen && !_controls.Open) _platform.SuppressUntilNeutral();
                if (_controls.Open)
                {
                    // the other machines of a group don't wait while the panel is open
                    if (game.Comm.Wrappers.IsActive)
                    {
                        _platform.BeginFrame(0, false, _controls.Bindings, new HashSet<ControllerButton>(), false);
                        game.Frame();
                    }
                    _controls.Draw(controlsTop, controlsBottom, controller.Connected);
                    Present();
                    return;
                }
                var injected = opt.Injected(frames);
                _platform.BeginFrame(injected & ~TouchBit, (injected & TouchBit) != 0,
                    _controls.Bindings, physicalPad, focused);
                game.Frame();
                if (opt.Resizes.TryGetValue(frames, out var size)) Win32.SetClientSize(_hwnd, size.W, size.H);
                if (opt.PresentCapture is { } cap && opt.Frames is { } end && frames == end - 1) _presenter.CaptureNext(cap);
                Present();
                frames++;
                if (opt.Snapshot is { } sdir && opt.SnapshotFrames.Contains(frames)) Snapshot(sdir, $"f{frames:D5}_");
                if (opt.Frames is { } n && frames >= n) last = true;
            }
        }
        finally
        {
            _step = null;
            Win32.timeEndPeriod(1);
        }
        save.Flush();
        if (opt.Snapshot is { } dir) Snapshot(dir, "");
        if (_hwnd != 0) Win32.DestroyWindow(_hwnd);
        return 0;
    }

    /// <summary>Pseudo-button for --press: "Touch@N" touches the bottom screen centre on frame N.</summary>
    internal const PadButtons TouchBit = (PadButtons)0x8000_0000;

    private static void Snapshot(string dir, string prefix)
    {
        if (_screens is null) return;
        Directory.CreateDirectory(dir);
        var (top, bottom) = _screens.Read();
        Bmp.Write(Path.Combine(dir, prefix + "top.bmp"), top);
        Bmp.Write(Path.Combine(dir, prefix + "bottom.bmp"), bottom);
    }

    private static nint CreateWindow(int scale)
    {
        _wndProc = WndProc;
        nint instance = Win32.GetModuleHandle(0);
        const string cls = "JusHostWindow";
        var wc = new Win32.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Win32.WNDCLASSEXW>(),
            style = 0x0003,                                       // CS_HREDRAW | CS_VREDRAW
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            hCursor = Win32.LoadCursor(0, Win32.IDC_ARROW),
            hbrBackground = Win32.GetStockObject(4 /* BLACK_BRUSH */),
            lpszClassName = Marshal.StringToHGlobalUni(cls),
        };
        if (Win32.RegisterClassEx(wc) == 0) throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastPInvokeError()}");
        var r = new Win32.RECT { right = IScreen.Width * scale, bottom = IScreen.Height * 2 * scale };
        Win32.AdjustWindowRect(ref r, Win32.WS_OVERLAPPEDWINDOW, false);
        nint hwnd = Win32.CreateWindowEx(0, cls, "JUS", Win32.WS_OVERLAPPEDWINDOW | Win32.WS_VISIBLE,
            Win32.CW_USEDEFAULT, Win32.CW_USEDEFAULT, r.right - r.left, r.bottom - r.top, 0, 0, instance, 0);
        if (hwnd == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        return hwnd;
    }

    /// <summary>Where the two screens sit in the client area (aspect-preserving, centred).</summary>
    private static (int X, int Y, int W, int H) Layout()
    {
        Win32.GetClientRect(_hwnd, out var rc);
        int cw = Math.Max(1, rc.right), ch = Math.Max(1, rc.bottom);
        double scale = Math.Min(cw / (double)IScreen.Width, ch / (double)(IScreen.Height * 2));
        int w = (int)(IScreen.Width * scale), h = (int)(IScreen.Height * scale);
        return ((cw - w) / 2, (ch - 2 * h) / 2, w, h);
    }

    /// <summary>Hand both screens (brightness applied) to the selected presenter.</summary>
    private static void Present()
    {
        if (_screens is null || _presenter is null) return;
        if (_controls?.Open == true && _controlsTop is not null && _controlsBottom is not null)
        {
            _screens.Skip();
            _presenter.Present(_controlsTop.Presented, _controlsBottom.Presented);
        }
        else _screens.Present();
    }

    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case Win32.WM_CLOSE:
                _quit = true;
                Win32.DestroyWindow(hwnd);
                _hwnd = 0;
                return 0;
            case Win32.WM_DESTROY:
                Win32.PostQuitMessage(0);
                return 0;
            case Win32.WM_PAINT:
                var ps = default(Win32.PAINTSTRUCT);
                Win32.BeginPaint(hwnd, out ps);
                Win32.EndPaint(hwnd, ps);
                Present();
                return 0;
            case Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN:
                int vk = (int)wParam;
                bool repeat = ((long)lParam & (1L << 30)) != 0;
                if (_scripted) return 0;
                // F11, or Alt+Enter (WM_SYSKEYDOWN with the context bit 29): borderless fullscreen
                if (vk == 0x7A || (vk == 0x0D && msg == Win32.WM_SYSKEYDOWN && ((long)lParam & (1L << 29)) != 0))
                {
                    if (!repeat) Win32.SetFullscreen(hwnd, !Win32.IsFullscreen);
                    return 0;
                }
                if (vk == 0x70)
                {
                    if (!repeat && _controls is not null)
                    {
                        _controls.Toggle();
                        _platform?.SuppressUntilNeutral();
                        if (_controls.Open) _controls.Draw(_controlsTop!, _controlsBottom!, false);
                    }
                    return 0;
                }
                if (_controls?.Open == true)
                {
                    _platform?.Key(vk, true);
                    if (!repeat)
                    {
                        _controls.Key(vk);
                        if (!_controls.Open) _platform?.SuppressUntilNeutral();
                    }
                    return 0;
                }
                if (vk == 0x1B) { if (!repeat) Win32.SendClose(hwnd); return 0; }
                _platform?.Key(vk, true);
                return 0;
            case Win32.WM_KEYUP or Win32.WM_SYSKEYUP:
                _platform?.Key((int)wParam, false);
                return 0;
            // Windows runs its own message loop while the window is moved or sized: a timer keeps the game going
            case Win32.WM_ENTERSIZEMOVE:
                Win32.SetTimer(hwnd, 1, 10, 0);
                return 0;
            case Win32.WM_EXITSIZEMOVE:
                Win32.KillTimer(hwnd, 1);
                return 0;
            case Win32.WM_TIMER:
                if (_quit || _stepError is not null) return 0;
                try { _step?.Invoke(); }
                catch (Exception ex) { _stepError = ex; }                             // must not pass through Windows; the loop throws it
                return 0;
            case Win32.WM_KILLFOCUS:
                _platform?.ReleaseAll();
                break;
            case Win32.WM_LBUTTONDOWN or Win32.WM_MOUSEMOVE or Win32.WM_LBUTTONUP:
                if (_platform is not null)
                {
                    var (x, y, w, h) = Layout();
                    int mx = Win32.LoWord(lParam), my = Win32.HiWord(lParam);
                    bool down = msg != Win32.WM_LBUTTONUP && ((long)wParam & 1) != 0;
                    int tx = (mx - x) * IScreen.Width / Math.Max(1, w), ty = (my - y - h) * IScreen.Height / Math.Max(1, h);
                    bool inside = tx is >= 0 and < IScreen.Width && ty is >= 0 and < IScreen.Height;
                    if (_scripted) return 0;
                    if (_ignoreMouseUntilUp)
                    {
                        if (msg == Win32.WM_LBUTTONUP || !down) _ignoreMouseUntilUp = false;
                        return 0;
                    }
                    if (_controls?.Open == true)
                    {
                        if (msg == Win32.WM_LBUTTONDOWN && inside)
                        {
                            _controls.Click(tx, ty);
                            if (!_controls.Open) { _platform.SuppressUntilNeutral(); _ignoreMouseUntilUp = true; }
                        }
                        return 0;
                    }
                    _platform.Touch(down && inside, Math.Clamp(tx, 0, IScreen.Width - 1), Math.Clamp(ty, 0, IScreen.Height - 1));
                }
                return 0;
        }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}

/// <summary>Command-line options for scripted runs.</summary>
internal sealed record Options(long? Frames, string? Snapshot, Dictionary<long, PadButtons> Presses,
    HashSet<long> SnapshotFrames, string? Rom, string? Data, string? SaveSeed, bool Mute = false,
    string? Renderer = null, string? PresentCapture = null, string? SavePath = null)
{
    /// <summary>--resize "WxH@frame,…": client-area sizes to set at given frames (0x0 = minimise).</summary>
    public Dictionary<long, (int W, int H)> Resizes { get; init; } = [];
    /// <summary>--scale N: initial window size as N x (256x384); null = jus.json / 2.</summary>
    public int? Scale { get; init; }
    /// <summary>--draw: gpu or cpu; null = jus.json / the graphics card.</summary>
    public string? Draw { get; init; }

    /// <summary>--seed; the game then also counts its time in frames, so runs repeat exactly.</summary>
    public uint? Seed { get; init; }

    /// <summary>--fullscreen / --windowed; null = jus.json.</summary>
    public bool? Fullscreen { get; init; }

    /// <summary>--wifi-server; null = jus.json / WiiLink WFC.</summary>
    public string? WifiServer { get; init; }
    /// <summary>--player-name; null = jus.json / the save's name.</summary>
    public string? PlayerName { get; init; }

    public static Options Parse(string[] args)
    {
        string? wifiServer = null, playerName = null, draw = null;
        long? frames = null; string? snap = null, rom = null, data = null, saveSeed = null, renderer = null, capture = null, savePath = null;
        bool mute = false;
        uint? seed = null;
        int? scale = null; bool? fullscreen = null;
        var resizes = new Dictionary<long, (int, int)>();
        var presses = new Dictionary<long, PadButtons>();
        var at = new HashSet<long>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--frames": frames = long.Parse(args[++i]); break;
                case "--snapshot": snap = args[++i]; break;
                case "--snapshot-at": foreach (var f in args[++i].Split(',')) at.Add(long.Parse(f)); break;
                case "--rom": rom = args[++i]; break;
                case "--data": data = args[++i]; break;
                case "--save-seed": saveSeed = args[++i]; break;
                case "--save": savePath = args[++i]; break;   // backup file to use instead of %LOCALAPPDATA%\JUS\JUS.sav
                case "--mute": mute = true; break;
                case "--seed": seed = uint.Parse(args[++i]); break;
                case "--wifi-server": wifiServer = args[++i]; break;
                case "--player-name": playerName = args[++i]; break;
                case "--scale": scale = Math.Clamp(int.Parse(args[++i]), 1, 8); break;
                case "--fullscreen": fullscreen = true; break;
                case "--windowed": fullscreen = false; break;
                case "--draw":
                    draw = args[++i].ToLowerInvariant();
                    if (draw is not ("gpu" or "cpu")) throw new ArgumentException($"--draw {draw}: gpu or cpu");
                    break;
                case "--renderer": renderer = args[++i]; break;
                case "--present-capture": capture = args[++i]; break;
                case "--resize":
                    foreach (var item in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var parts = item.Split('@');
                        var wh = parts[0].Split('x');
                        resizes[long.Parse(parts[1])] = (int.Parse(wh[0]), int.Parse(wh[1]));
                    }
                    break;
                case "--press":
                    foreach (var item in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var (b, f) = (item.Split('@')[0], long.Parse(item.Split('@')[1]));
                        var button = b.Equals("Touch", StringComparison.OrdinalIgnoreCase)
                            ? Program.TouchBit : Enum.Parse<PadButtons>(b, ignoreCase: true);
                        presses[f] = presses.GetValueOrDefault(f) | button;
                    }
                    break;
            }
        }
        return new(frames, snap, presses, at, rom, data, saveSeed, mute, renderer, capture, savePath) { Seed = seed, Draw = draw, Resizes = resizes, Scale = scale, Fullscreen = fullscreen, WifiServer = wifiServer, PlayerName = playerName };
    }

    /// <summary>Frames an injected press is held: scenes such as the Opening sample the pad once per
    /// movie frame (30 fps), so a 1-frame press could fall between two samples.</summary>
    public const int HoldFrames = 4;

    public PadButtons Injected(long frame)
    {
        var held = PadButtons.None;
        for (long f = frame - HoldFrames + 1; f <= frame; f++) held |= Presses.GetValueOrDefault(f);
        return held;
    }
}

/// <summary>Minimal 32-bit BMP writer for snapshots.</summary>
internal static class Bmp
{
    public static void Write(string path, ReadOnlySpan<uint> pixels) => Write(path, pixels, IScreen.Width, IScreen.Height);

    public static void Write(string path, ReadOnlySpan<uint> pixels, int w, int h)
    {
        int size = 54 + w * h * 4;
        pixels = pixels[..(w * h)];
        using var bw = new BinaryWriter(File.Create(path));
        bw.Write((ushort)0x4D42); bw.Write(size); bw.Write(0); bw.Write(54);
        bw.Write(40); bw.Write(w); bw.Write(-h); bw.Write((ushort)1); bw.Write((ushort)32);
        bw.Write(0); bw.Write(w * h * 4); bw.Write(2835); bw.Write(2835); bw.Write(0); bw.Write(0);
        foreach (uint p in pixels) bw.Write(p | 0xFF000000);
    }
}
