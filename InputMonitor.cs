using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public class InputMonitor : IDisposable
{
    // Ê±¼ä´Á£¨UTC£©
    public DateTime LastKeyboardInputUtc { get; private set; } = DateTime.MinValue;
    public DateTime LastMouseInputUtc { get; private set; } = DateTime.MinValue;
    public DateTime LastGamepadInputUtc { get; private set; } = DateTime.MinValue;

    // Hooks
    private const int WH_KEYBOARD_LL = 13;
    private const int WH_MOUSE_LL = 14;
    private IntPtr _keyboardHook = IntPtr.Zero;
    private IntPtr _mouseHook = IntPtr.Zero;
    private LowLevelProc _keyboardProc;
    private LowLevelProc _mouseProc;

    // XInput
    private delegate uint XInputGetStateDelegate(int dwUserIndex, out XINPUT_STATE pState);
    private XInputGetStateDelegate _xinputGetState;
    private Timer _gamepadPollTimer;
    private readonly int _gamepadPollIntervalMs;

    // Keep last packet numbers to detect changes
    private readonly uint[] _lastPacket = new uint[4];

    public InputMonitor(int gamepadPollIntervalMs = 100)
    {
        _gamepadPollIntervalMs = Math.Max(20, gamepadPollIntervalMs);
    }

    public void Start()
    {
        // Install hooks
        _keyboardProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;
        _keyboardHook = SetHook(WH_KEYBOARD_LL, _keyboardProc);
        _mouseHook = SetHook(WH_MOUSE_LL, _mouseProc);

        // Try load XInput
        TryLoadXInput();

        // Start gamepad poll timer if XInput available
        if (_xinputGetState != null)
        {
            _gamepadPollTimer = new Timer(GamepadPollCallback, null, 0, _gamepadPollIntervalMs);
        }
    }

    public void Stop()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        _gamepadPollTimer?.Dispose();
        _gamepadPollTimer = null;
    }

    // Query helpers
    public bool HasKeyboardInputWithin(TimeSpan window) =>
        (DateTime.UtcNow - LastKeyboardInputUtc) <= window;

    public bool HasMouseInputWithin(TimeSpan window) =>
        (DateTime.UtcNow - LastMouseInputUtc) <= window;

    public bool HasGamepadInputWithin(TimeSpan window) =>
        (DateTime.UtcNow - LastGamepadInputUtc) <= window;

    // Dispose
    public void Dispose()
    {
        Stop();
    }

    #region Keyboard/Mouse Hooks

    private IntPtr SetHook(int idHook, LowLevelProc proc)
    {
        using (Process curProcess = Process.GetCurrentProcess())
        using (ProcessModule curModule = curProcess.MainModule)
        {
            IntPtr moduleHandle = GetModuleHandle(curModule.ModuleName);
            return SetWindowsHookEx(idHook, proc, moduleHandle, 0);
        }
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            // Record keyboard input time
            LastKeyboardInputUtc = DateTime.UtcNow;
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            // Record mouse input time
            LastMouseInputUtc = DateTime.UtcNow;
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    #endregion

    #region Gamepad Polling (XInput)

    private void GamepadPollCallback(object state)
    {
        for (int i = 0; i < 4; i++)
        {
            if (_xinputGetState == null) break;
            try
            {
                XINPUT_STATE xs;
                uint res = _xinputGetState(i, out xs);
                const uint ERROR_SUCCESS = 0;
                if (res == ERROR_SUCCESS)
                {
                    // detect change by packet number or buttons
                    if (xs.dwPacketNumber != _lastPacket[i])
                    {
                        _lastPacket[i] = xs.dwPacketNumber;
                        LastGamepadInputUtc = DateTime.UtcNow;
                    }
                }
            }
            catch
            {
                // ignore errors from dynamic call
            }
        }
    }

    private void TryLoadXInput()
    {
        string[] candidates = new[] { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" };
        foreach (var name in candidates)
        {
            IntPtr lib = LoadLibrary(name);
            if (lib != IntPtr.Zero)
            {
                IntPtr proc = GetProcAddress(lib, "XInputGetState");
                if (proc != IntPtr.Zero)
                {
                    _xinputGetState = Marshal.GetDelegateForFunctionPointer<XInputGetStateDelegate>(proc);
                    return;
                }
                // Not found: free
                FreeLibrary(lib);
            }
        }
        _xinputGetState = null; // not available
    }

    #endregion

    #region Native interop & structs

    private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadLibrary(string lpFileName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hModule);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    #endregion
}