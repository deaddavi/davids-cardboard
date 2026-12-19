using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DavidsCardboard.Server.Input;

/// <summary>
/// Hook globale del mouse (WH_MOUSE_LL). I pulsanti e la rotellina del mouse possono essere
/// assegnati alle azioni proprio come i tasti della tastiera; se bindati e la soppressione è
/// attiva vengono inghiottiti così al gioco arriva solo il gamepad virtuale.
/// La rotellina non ha un evento di rilascio: ogni scatto genera un impulso (premuto per
/// <see cref="WheelPulseMs"/> millisecondi e poi rilasciato) abbastanza lungo da essere visto
/// dai giochi. Il movimento del puntatore non viene toccato (lo gestisce <see cref="MouseMover"/>).
/// </summary>
public sealed class MouseHook : IDisposable
{
    private const int WhMouseLl = 14;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmRButtonDown = 0x0204;
    private const int WmRButtonUp = 0x0205;
    private const int WmMButtonDown = 0x0207;
    private const int WmMButtonUp = 0x0208;
    private const int WmMouseWheel = 0x020A;
    private const int WmXButtonDown = 0x020B;
    private const int WmXButtonUp = 0x020C;
    private const int WmMouseHWheel = 0x020E;
    private const uint WmQuit = 0x0012;
    private const uint PmNoRemove = 0x0000;
    private const uint LlmhfInjected = 0x01;
    private const uint LlmhfLowerIlInjected = 0x02;
    private const int WheelPulseMs = 140;

    private readonly GamepadRuntime _runtime;
    private readonly ILogger<MouseHook> _logger;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly object _wheelGate = new();
    private readonly System.Threading.Timer _wheelTimer;

    // Accessibili solo dal thread del hook.
    private readonly HashSet<string> _pressed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _suppressed = new(StringComparer.Ordinal);

    // Protetto da _wheelGate: token della rotellina attualmente "premuto" dall'impulso.
    private string? _activeWheelToken;

    // Il delegate deve restare referenziato per tutta la vita dell'hook.
    private readonly LowLevelMouseProc _proc;
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hookId;
    private volatile bool _stopping;
    private volatile bool _active;
    private string? _lastError;
    private bool _disposed;

    public MouseHook(GamepadRuntime runtime, ILogger<MouseHook> logger)
    {
        _runtime = runtime;
        _logger = logger;
        _proc = HookCallback;
        _wheelTimer = new System.Threading.Timer(OnWheelPulseElapsed, null, Timeout.Infinite, Timeout.Infinite);
    }

    public bool IsActive => _active;
    public string? LastError => _lastError;

    public void Start()
    {
        if (!OperatingSystem.IsWindows())
        {
            _lastError = "Hook mouse disponibile solo su Windows.";
            _logger.LogWarning("{Error}", _lastError);
            return;
        }

        if (_thread is not null)
        {
            return;
        }

        _thread = new Thread(HookThreadMain)
        {
            IsBackground = true,
            Name = "DavidsCardboard Mouse Hook",
        };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(3));

        if (_active)
        {
            _logger.LogInformation("Hook mouse globale attivo.");
        }
        else
        {
            _logger.LogWarning("Hook mouse non attivo: {Error}", _lastError ?? "timeout di avvio.");
        }
    }

    private void HookThreadMain()
    {
        _threadId = GetCurrentThreadId();
        try
        {
            _hookId = SetWindowsHookEx(WhMouseLl, _proc, GetModuleHandle(null), 0);
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            _ready.Set();
            return;
        }

        if (_hookId == IntPtr.Zero)
        {
            _lastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            _ready.Set();
            return;
        }

        // Forza la creazione della coda di messaggi prima di segnalare l'avvio,
        // così PostThreadMessage(WM_QUIT) non può fallire.
        PeekMessage(out _, IntPtr.Zero, 0, 0, PmNoRemove);
        _active = true;
        _ready.Set();

        try
        {
            while (!_stopping && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        finally
        {
            _active = false;
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }

            _pressed.Clear();
            _suppressed.Clear();
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        var suppress = false;

        try
        {
            var message = wParam.ToInt32();
            var isButtonDown = message is WmLButtonDown or WmRButtonDown or WmMButtonDown or WmXButtonDown;
            var isButtonUp = message is WmLButtonUp or WmRButtonUp or WmMButtonUp or WmXButtonUp;
            var isWheel = message is WmMouseWheel or WmMouseHWheel;

            if (isButtonDown || isButtonUp || isWheel)
            {
                var data = Marshal.PtrToStructure<MsLlHookStruct>(lParam);

                // Ignoriamo input sintetico (es. altri remapper): evitiamo loop e non lo sopprimiamo.
                if ((data.Flags & (LlmhfInjected | LlmhfLowerIlInjected)) == 0)
                {
                    if (isWheel)
                    {
                        suppress = HandleWheel(message, data.MouseData);
                    }
                    else
                    {
                        var token = MapButton(message, data.MouseData);
                        if (token is not null)
                        {
                            HandleButton(token, isButtonDown, ref suppress);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // Mai far trapelare eccezioni dal callback: Windows rimuoverebbe l'hook.
            _logger.LogError(ex, "Errore nel callback del hook mouse.");
            suppress = false;
        }

        return suppress ? new IntPtr(1) : CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private void HandleButton(string token, bool isDown, ref bool suppress)
    {
        if (isDown)
        {
            _pressed.Add(token);
        }
        else
        {
            _pressed.Remove(token);
        }

        if (_runtime.IsPaused)
        {
            // In pausa i click passano indenni al PC: nessuna soppressione, nessun input al motore.
            _suppressed.Remove(token);
            return;
        }

        if (isDown)
        {
            suppress = _runtime.ShouldSuppress(token) || _suppressed.Contains(token);
            if (suppress)
            {
                _suppressed.Add(token);
            }

            _runtime.SetInput(token, true);
        }
        else
        {
            _runtime.SetInput(token, false);
            if (_suppressed.Remove(token))
            {
                suppress = true;
            }
        }
    }

    private bool HandleWheel(int message, uint mouseData)
    {
        var delta = unchecked((short)(mouseData >> 16));
        if (delta == 0)
        {
            return false;
        }

        string token;
        if (message == WmMouseWheel)
        {
            token = delta > 0 ? "WheelUp" : "WheelDown";
        }
        else
        {
            // WM_MOUSEHWHEEL positivo = inclinazione verso destra.
            token = delta > 0 ? "WheelRight" : "WheelLeft";
        }

        if (_runtime.IsPaused)
        {
            _suppressed.Remove(token);
            return false;
        }

        var suppress = _runtime.ShouldSuppress(token);
        PulseWheel(token);
        return suppress;
    }

    private void PulseWheel(string token)
    {
        lock (_wheelGate)
        {
            if (_activeWheelToken is not null && _activeWheelToken != token)
            {
                _runtime.SetInput(_activeWheelToken, false);
            }

            _activeWheelToken = token;
            _runtime.SetInput(token, true);
            _wheelTimer.Change(WheelPulseMs, Timeout.Infinite);
        }
    }

    private void OnWheelPulseElapsed(object? state)
    {
        lock (_wheelGate)
        {
            var token = _activeWheelToken;
            _activeWheelToken = null;
            if (token is null)
            {
                return;
            }

            try
            {
                _runtime.SetInput(token, false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Rilascio dell'impulso rotellina fallito.");
            }
        }
    }

    private static string? MapButton(int message, uint mouseData)
    {
        switch (message)
        {
            case WmLButtonDown:
            case WmLButtonUp:
                return "MouseLeft";
            case WmRButtonDown:
            case WmRButtonUp:
                return "MouseRight";
            case WmMButtonDown:
            case WmMButtonUp:
                return "MouseMiddle";
            case WmXButtonDown:
            case WmXButtonUp:
                return ((mouseData >> 16) & 0xFFFF) switch
                {
                    1 => "MouseBack",
                    2 => "MouseForward",
                    _ => null,
                };
            default:
                return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var thread = _thread;
        if (thread is not null && thread.IsAlive)
        {
            _stopping = true;
            PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
            thread.Join(TimeSpan.FromSeconds(2));
        }

        lock (_wheelGate)
        {
            _activeWheelToken = null;
        }

        _wheelTimer.Dispose();
        _runtime.ResetInputs();
        _ready.Dispose();
    }

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsLlHookStruct
    {
        public Point Pt;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Pt;
        public uint LPrivate;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref Msg lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Msg lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
