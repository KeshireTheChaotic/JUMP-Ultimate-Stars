using Jus.Game.Net.Wfc;

namespace Jus.Game.Net.Comm;

/// <summary>The message window a menu lends to the Wi-Fi session (CommonWindow, overlay 12).</summary>
public interface IWiFiWindow
{
    /// <summary>FUN_021BAC28.</summary>
    void Show(int id, int number = 0);
    /// <summary>FUN_021BACE0.</summary>
    void RequestClose();
    /// <summary>FUN_021BAD2C.</summary>
    bool Closed { get; }
    /// <summary>FUN_021BACF4: a message is on screen.</summary>
    bool Open { get; }
    /// <summary>FUN_021BACFC: the first button was chosen.</summary>
    bool Yes { get; }
    /// <summary>FUN_021BAD88: show that something is going on.</summary>
    void ShowBusy();
}

/// <summary>
/// The questions and messages of the Wi-Fi session: the 0x14-byte object at work +0x1BE0 (0x021A3178..0x021A34F8, overlay
/// 10) and the function that shows them (0x02167720, overlay 7), with the error window 0x0216747C. It lives as long as the
/// session.
/// </summary>
public sealed class WiFiWindow
{
    private readonly WiFiGame _wifi;
    private readonly JusGame _game;
    private IWiFiWindow? _window;                                                     // +0
    private int _showErrors;                                                          // +8: bit 0 = all, bit 1 = a fatal one
    private bool _endAfterError;                                                      // +9
    private bool _leftWithDialog;                                                     // +0xC
    private bool _ended;                                                              // +0xA
    private int _shown;                                                               // +0xE: 1 = waits for its end, 2 = stays
    private int _saving;                                                              // +0xF
    private bool _second;                                                             // +0x10
    private IEnumerator<bool>? _error;

    internal WiFiWindow(JusGame game, WiFiGame wifi)
    {
        _game = game;
        _wifi = wifi;
    }

    /// <summary>+0xB: the player did not want to connect.</summary>
    public bool GivenUp { get; private set; }
    /// <summary>+0xD (FUN_021A3264): there is an error that no window has dealt with.</summary>
    public bool HasError { get; private set; }

    /// <summary>FUN_021A3228.</summary>
    /// <param name="showErrors">Bit 0: errors get a window here; bit 1: a fatal one too. 0 leaves them to the menu.</param>
    /// <param name="endAfterError">The session ends with the first error instead of logging in again.</param>
    public void Attach(IWiFiWindow? window, int showErrors, bool endAfterError) =>
        (_window, _showErrors, _endAfterError) = (window, showErrors & 0xFF, endAfterError);

    /// <summary>FUN_021A3248.</summary>
    public void Detach() => _window = null;

    /// <summary>FUN_021A3348: the session has ended here, after its last message or an error.</summary>
    public bool IsLeft => _ended && (_leftWithDialog || HasError);

    /// <summary>FUN_021A3280.</summary>
    public bool HasFatalError => HasError && _wifi.Error.Kind == WfcErrorKind.Fatal;
    /// <summary>FUN_021A32A8: the menu need not wait any longer.</summary>
    public bool IsDecided => _wifi.IsOver || _wifi.Stage > WiFiStage.LoggedIn || GivenUp || (HasError && _showErrors != 0);
    /// <summary>FUN_021A32FC.</summary>
    public bool IsConnected => !_wifi.IsOver && _wifi.Stage > WiFiStage.LoggedIn && !HasError && !GivenUp;

    /// <summary>The object's task 0x021A3390.</summary>
    internal void Update()
    {
        if (_error is { } e)
        {
            if (e.MoveNext()) return;
            _error = null;
            HasError = !_goesOn;
            if (HasError)
            {
                End();
                return;
            }
        }
        else if (_showErrors != 0)
        {
            if (!_wifi.IsClosed) HasError = false;
            else if (_wifi.LocalError != 0 || _wifi.Error.Kind != WfcErrorKind.None && (_showErrors & (_wifi.Error.Kind == WfcErrorKind.Fatal ? 2 : 1)) != 0)
            {
                _error = ErrorWindow().GetEnumerator();
                Update();
                return;
            }
        }
        if (GivenUp || _leftWithDialog) End();
    }

    private void End()
    {
        _wifi.End();
        _ended = true;
    }

    private bool WindowClosed => _window?.Closed ?? true;                             // FUN_02167A48

    /// <summary>FUN_02167A60: show a message and say when it has been closed.</summary>
    private bool ShowAndWait(int id)
    {
        if (_shown == 2)
        {
            _window?.RequestClose();
            if (WindowClosed) _shown = 0;
        }
        if (_shown == 0)
        {
            _shown = 1;
            _window?.Show(id);
        }
        if (_shown != 1 || !WindowClosed) return false;
        _shown = 0;
        return true;
    }

    private void Stay(int id)
    {
        _window?.Show(id);
        _shown = 2;
    }

    /// <summary>0x021A34D0 and 0x02167720. The session calls it each frame until it answers true; for a question's second
    /// number that is a yes.</summary>
    internal bool Dialog(int id)
    {
        switch (id)
        {
            case 0: return ShowAndWait(0x27);
            case 2:
                if (!ShowAndWait(_second ? 0x2A : 0x29)) return false;
                _second = !_second;
                return !_second;
            case 4: return ShowAndWait(0x47);
            case 5: return ShowAndWait(0x2B);
            case 7: return ShowAndWait(0x26);
            case 9: Stay(0x2C); return false;
            case 0xA:
                _window?.RequestClose();
                if (!WindowClosed) return false;
                _shown = 0;
                return true;
            case 0xB: return SaveStep();
            case 0xC: return ShowAndWait(0x2D);
            case 0xD: GivenUp = true; return false;
            case 0xE: return ShowAndWait(0x2E);
            case 0x10: Stay(0x2F); return false;
            case 0x11:
                if (!ShowAndWait(0x30)) return false;
                _leftWithDialog = true;
                return true;
            case 0x12: HasError = true; return false;
            case 1 or 3 or 6 or 8 or 0xF: return _window?.Yes ?? true;
            default: return false;
        }
    }

    /// <summary>The account is saved (case 0xB); the count is +0xF.</summary>
    private bool SaveStep()
    {
        switch (_saving)
        {
            case 0:
                ShowAndWait(0x10);
                if (_shown != 1) return false;
                _window?.ShowBusy();
                break;
            case 0x14:
                _game.Globals.SoftResetEnabled = false;                               // FUN_0206DCDC(0)
                bool ok = _game.Globals.Save.Save(_game.Platform.Save).Ok;            // Record::RecordSave
                if (ok) _game.Globals.SoftResetEnabled = true;
                _saving = ok ? 0x32 : 0x50;
                _shown = 2;
                return false;
            case 0x3C:
                if (!ShowAndWait(0x28)) return false;
                _saving = 0;
                return true;
            case 0x5A:
                ShowAndWait(0x11);
                if (_shown != 1) return false;
                break;
            case 0x6E:
                Stop();
                return false;
        }
        _saving++;
        return false;
    }

    /// <summary>FUN_0206DD40: the game ends here; the console has to be switched off.</summary>
    private void Stop()
    {
        _game.Platform.Sound.StopAll();
        _game.Comm.Close();
        _game.Halt("the end after an error on the Wi-Fi connection (FUN_0206DD40)");
    }

    private bool _goesOn;

    /// <summary>FUN_0216747C; every yield is a frame it waits. <see cref="_goesOn"/>: the session is not over.</summary>
    private IEnumerable<bool> ErrorWindow()
    {
        if (_window is { Open: true, Closed: false })
        {
            _window.RequestClose();
            while (!WindowClosed) yield return true;
        }
        while (_window is null) yield return true;
        var error = _wifi.Error;
        int message = WiFiGame.ErrorMessage(error), local = _wifi.LocalError;
        _wifi.CleanUpAfterError();
        _game.Platform.Sound.PlayEffect(0x78, 0xB);
        if (message != -1) _window?.Show(message + 0x15, -error.Code);
        else if (local == 0) _window?.Show(error.Kind is WfcErrorKind.Disconnect or WfcErrorKind.Fatal ? 0x23 : 0x22, -1);
        else if (local == 3) _window?.Show(0x4F);
        else _window?.Show(0x22, -1);
        _shown = 0;
        yield return true;
        while (!WindowClosed) yield return true;
        if (error.Kind == WfcErrorKind.Fatal)
        {
            _window?.Show(0x45);
            for (int i = 0; i < 0x14; i++) yield return true;
            _goesOn = false;
            Stop();
            yield break;
        }
        _goesOn = _wifi.Recover(!_endAfterError);
    }
}
