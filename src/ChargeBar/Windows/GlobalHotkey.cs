using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ChargeBar.Core;

namespace ChargeBar.Windows;

internal sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0xCBA1;
    private readonly object _gate = new();
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hwnd;
    private NativeMethods.WndProc? _wndProc;
    private HotkeyBinding _binding = HotkeyBinding.Empty();
    private bool _registered;
    private bool _disposed;

    public event Action? Pressed;
    public string? LastError { get; private set; }

    public void Apply(string? stored)
    {
        HotkeyBinding.TryParse(stored, out var binding);
        Apply(binding);
    }

    public void Apply(HotkeyBinding binding)
    {
        lock (_gate)
        {
            _binding = binding.IsEmpty ? HotkeyBinding.Empty() : binding.Clone();
            LastError = null;
            if (!OperatingSystem.IsWindows())
                return;
            EnsureThread();
            if (_hwnd != IntPtr.Zero)
                RegisterOnWindow();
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

        lock (_gate)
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
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }

        if (_binding.IsEmpty)
            return;

        var vk = _binding.VirtualKey();
        if (vk == 0)
        {
            LastError = "Эту клавишу нельзя назначить.";
            return;
        }

        if (!NativeMethods.RegisterHotKey(_hwnd, HotkeyId, _binding.ModifierFlags(), vk))
        {
            LastError = "Эта клавиша уже занята другой программой. Выберите другую.";
            return;
        }

        _registered = true;
    }

    [SupportedOSPlatform("windows")]
    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            return IntPtr.Zero;
        }

        if (msg == NativeMethods.WM_CLOSE || msg == NativeMethods.WM_DESTROY)
        {
            if (_registered)
            {
                NativeMethods.UnregisterHotKey(hWnd, HotkeyId);
                _registered = false;
            }
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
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
