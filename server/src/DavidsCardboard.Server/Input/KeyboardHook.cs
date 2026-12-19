using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DavidsCardboard.Server.Input;

/// <summary>
/// Hook globale della tastiera (WH_KEYBOARD_LL). Funziona anche quando il gioco è in primo
/// piano. I tasti bindati possono essere soppressi (soppressione configurabile nel profilo)
/// così al gioco arriva solo il gamepad virtuale.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint WmQuit = 0x0012;
    private const uint PmNoRemove = 0x0000;
    private const uint LlkhfExtended = 0x01;
    private const uint LlkhfInjected = 0x10;

    private readonly GamepadRuntime _runtime;
    private readonly ILogger<KeyboardHook> _logger;
    private readonly ManualResetEventSlim _ready = new(false);

    // Accessibili solo dal thread del hook.
    private readonly HashSet<string> _pressed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _suppressed = new(StringComparer.Ordinal);

    // Il delegate deve restare referenziato per tutta la vita dell'hook.
    private readonly LowLevelKeyboardProc _proc;
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hookId;
    private volatile bool _stopping;
    private volatile bool _active;
    private string? _lastError;
    private bool _disposed;

    public KeyboardHook(GamepadRuntime runtime, ILogger<KeyboardHook> logger)
    {
        _runtime = runtime;
        _logger = logger;
        _proc = HookCallback;
    }

    public bool IsActive => _active;
    public string? LastError => _lastError;

    public void Start()
    {
        if (!OperatingSystem.IsWindows())
        {
            _lastError = "Hook tastiera disponibile solo su Windows.";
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
            Name = "DavidsCardboard Keyboard Hook",
        };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(3));

        if (_active)
        {
            _logger.LogInformation("Hook tastiera globale attivo.");
        }
        else
        {
            _logger.LogWarning("Hook tastiera non attivo: {Error}", _lastError ?? "timeout di avvio.");
        }
    }

    private void HookThreadMain()
    {
        _threadId = GetCurrentThreadId();
        try
        {
            _hookId = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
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
            var isDown = message is WmKeyDown or WmSysKeyDown;
            var isUp = message is WmKeyUp or WmSysKeyUp;

            if (isDown || isUp)
            {
                var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);

                // Ignoriamo input sintetico (es. altri remapper): evitiamo loop e non lo sopprimiamo.
                if ((data.Flags & LlkhfInjected) == 0)
                {
                    var extended = (data.Flags & LlkhfExtended) != 0;
                    if (WindowsKeyMap.TryMap(data.VkCode, data.ScanCode, extended, out var token))
                    {
                        var wasDown = _pressed.Contains(token);
                        if (isDown)
                        {
                            _pressed.Add(token);
                        }
                        else
                        {
                            _pressed.Remove(token);
                        }

                        // Scorciatoia globale di pausa: Ctrl sinistro + Alt sinistro + P.
                        // Funziona sempre (anche con il browser in primo piano) e non viene soppressa.
                        if (isDown && token == "KeyP" && !wasDown && IsPauseComboDown())
                        {
                            var paused = _runtime.TogglePaused();
                            _logger.LogInformation("Test dei binding {State} con la scorciatoia Ctrl+Alt+P.", paused ? "in pausa" : "ripreso");
                            _pressed.Clear();
                            _suppressed.Clear();
                            return CallNextHookEx(_hookId, nCode, wParam, lParam);
                        }

                        if (_runtime.IsPaused)
                        {
                            // In pausa i tasti passano indenni al PC: nessuna soppressione, nessun input al motore.
                            _suppressed.Remove(token);
                        }
                        else if (isDown)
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
                            if (_suppressed.Remove(token))
                            {
                                suppress = true;
                            }

                            _runtime.SetInput(token, false);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // Mai far trapelare eccezioni dal callback: Windows rimuoverebbe l'hook.
            _logger.LogError(ex, "Errore nel callback del hook tastiera.");
            suppress = false;
        }

        return suppress ? new IntPtr(1) : CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    // Solo Ctrl e Alt di sinistra: AltGr (Ctrl sinistro + Alt destro) non attiva la scorciatoia.
    private bool IsPauseComboDown() =>
        _pressed.Contains("ControlLeft") && _pressed.Contains("AltLeft");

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

        _runtime.ResetInputs();
        _ready.Dispose();
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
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
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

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
