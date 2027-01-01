using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ChargeBar.Core;

namespace ChargeBar.Windows;

internal sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0xCBA1;
    private readonly object _gate = new();
    private readonly HotkeyPressGate _pressGate = new();
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hwnd;
    private NativeMethods.WndProc? _wndProc;
    private HotkeyBinding _binding = HotkeyBinding.Empty();
    private string _applied = "";
    private bool _registered;
    private bool _disposed;
    private long _pressStartedMs;

    public event Action? Pressed;
    public string? LastError { get; private set; }

    public void Apply(string? stored)
    {
        HotkeyBinding.TryParse(stored, out var binding);
        Apply(binding);
    }

    public void Apply(HotkeyBinding binding)
    {
        var stored = binding.IsEmpty ? "" : binding.ToStorage();
        lock (_gate)
        {
            if (string.Equals(_applied, stored, StringComparison.Ordinal) && (_hwnd != IntPtr.Zero || stored.Length == 0))
                return;

            _binding = binding.IsEmpty ? HotkeyBinding.Empty() : binding.Clone();
            _applied = stored;
            LastError = null;
            _pressGate.NotifyKeyReleased();
            if (!OperatingSystem.IsWindows())
                return;
            EnsureThread();
            if (_hwnd != IntPtr.Zero)
                NativeMethods.PostMessage(_hwnd, NativeMethods.WM_APP_REBIND, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (!OperatingSystem.IsWindows())
            return;
        DisposeWindows();
    }

    [SupportedOSPlatform("windows")]
    private void EnsureThread()
    {
        if (_thread is { IsAlive: true })
            return;

        var ready = new ManualResetEventSlim(false);
        _thread = new Thread(() => RunLoop(ready))
        {
            IsBackground = true,
            Name = "ChargeBarHotkey"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(TimeSpan.FromSeconds(2));
    }

    [SupportedOSPlatform("windows")]
    private void RunLoop(ManualResetEventSlim ready)
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _wndProc = WindowProc;
        var className = "ChargeBarHotkeyHost";
        var wndClass = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandle(null),
            lpszClassName = className
        };
        NativeMethods.RegisterClassEx(ref wndClass);
        _hwnd = NativeMethods.CreateWindowEx(
            0,
            className,
            "ChargeBarHotkey",
            0,
            0, 0, 0, 0,
            NativeMethods.HWND_MESSAGE,
            IntPtr.Zero,
            wndClass.hInstance,
            IntPtr.Zero);
        ready.Set();
        if (_hwnd == IntPtr.Zero)
        {
            LastError = "Не удалось назначить клавишу.";
            return;
        }

        RegisterOnWindow();

        while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessage(ref msg);
        }
    }

    [SupportedOSPlatform("windows")]
    private void RegisterOnWindow()
    {
        if (_hwnd == IntPtr.Zero)
            return;

        NativeMethods.KillTimer(_hwnd, NativeMethods.ReleaseTimerId);
        NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
        _registered = false;
        _pressGate.NotifyKeyReleased();

        HotkeyBinding binding;
        lock (_gate)
            binding = _binding.Clone();

        if (binding.IsEmpty)
            return;

        var vk = binding.VirtualKey();
        if (vk == 0)
        {
            LastError = "Эту клавишу нельзя назначить.";
            return;
        }

        if (!NativeMethods.RegisterHotKey(_hwnd, HotkeyId, binding.ModifierFlags(), vk))
        {
            LastError = "Эта клавиша уже занята другой программой. Выберите другую.";
            return;
        }

        _registered = true;
    }

    [SupportedOSPlatform("windows")]
    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_APP_REBIND)
        {
            RegisterOnWindow();
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HandleHotkeyPress();
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_TIMER && wParam == (IntPtr)NativeMethods.ReleaseTimerId)
        {
            PollKeyRelease();
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_CLOSE || msg == NativeMethods.WM_DESTROY)
        {
            NativeMethods.KillTimer(hWnd, NativeMethods.ReleaseTimerId);
            if (_registered)
            {
                NativeMethods.UnregisterHotKey(hWnd, HotkeyId);
                _registered = false;
            }
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    [SupportedOSPlatform("windows")]
    private void HandleHotkeyPress()
    {
        var now = Environment.TickCount64;
        if (!_pressGate.TryAcceptPress(now, KeyIsDown()))
            return;

        _pressStartedMs = now;
        NativeMethods.SetTimer(_hwnd, NativeMethods.ReleaseTimerId, 30, IntPtr.Zero);
        Pressed?.Invoke();
    }

    [SupportedOSPlatform("windows")]
    private void PollKeyRelease()
    {
        var now = Environment.TickCount64;
        if (!KeyIsDown() || now - _pressStartedMs >= HotkeyPressGate.StuckPressMs)
        {
            _pressGate.NotifyKeyReleased();
            NativeMethods.KillTimer(_hwnd, NativeMethods.ReleaseTimerId);
        }
    }

    [SupportedOSPlatform("windows")]
    private bool KeyIsDown()
    {
        uint vk;
        lock (_gate)
            vk = _binding.VirtualKey();
        if (vk == 0)
            return false;
        return (NativeMethods.GetAsyncKeyState((int)vk) & 0x8000) != 0;
    }

    [SupportedOSPlatform("windows")]
    private void DisposeWindows()
    {
        if (_hwnd != IntPtr.Zero)
            NativeMethods.PostMessage(_hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        if (_threadId != 0)
            NativeMethods.PostThreadMessage(_threadId, 0x0012, IntPtr.Zero, IntPtr.Zero); // WM_QUIT
        _thread?.Join(TimeSpan.FromSeconds(1));
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
