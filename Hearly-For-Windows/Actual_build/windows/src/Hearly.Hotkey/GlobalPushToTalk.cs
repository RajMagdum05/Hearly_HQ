using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Hearly.Hotkey;

/// <summary>
/// Registers Alt+X question gestures and the dedicated Alt+Shift+X screen action.
/// No keyboard hook or general keystroke collection.
/// Construct, register and dispose on the owning WPF dispatcher.
/// </summary>
public sealed class GlobalPushToTalk : IDisposable
{
    private const int HotkeyId = 0x4841, CancelId = 0x4842, ScreenId = 0x4844;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001, ModShift = 0x0004, ModNoRepeat = 0x4000;
    private const int VkMenu = 0x12, VkX = 0x58;

    private readonly HwndSource _source;
    private readonly DispatcherTimer _releaseTimer;
    private readonly PushToTalkController _controller = new();
    private bool _registered, _disposed, _cancelRegistered, _screenRegistered;

    public GlobalPushToTalk(HwndSource source)
    {
        _source = source;
        _releaseTimer = new DispatcherTimer(DispatcherPriority.Input, source.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(25)
        };
        _releaseTimer.Tick += CheckRelease;
        _controller.HeldChanged += held => HeldChanged?.Invoke(held);
    }

    public event Action<bool>? HeldChanged;
    // Windows may deliver WM_HOTKEY after a very quick tap has already ended.
    public event Action? Tapped, CancelRequested, ScreenRequested;
    public string? RegistrationError { get; private set; }

    public bool Register()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_registered) return true;

        _source.AddHook(ProcessMessage);
        if (!RegisterHotKey(_source.Handle, HotkeyId, ModAlt | ModNoRepeat, VkX))
        {
            RegistrationError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            _source.RemoveHook(ProcessMessage);
            return false;
        }

        RegistrationError = null;
        _registered = true;
        _screenRegistered = RegisterHotKey(_source.Handle, ScreenId, ModAlt | ModShift | ModNoRepeat, VkX);
        return true;
    }

    // Escape is reserved only while a question microphone or submitted question is active.
    public bool SetCancelEnabled(bool enabled)
    {
        if (enabled && !_cancelRegistered && _registered)
            _cancelRegistered = RegisterHotKey(_source.Handle, CancelId, ModNoRepeat, 0x1B);
        else if (!enabled && _cancelRegistered)
        {
            UnregisterHotKey(_source.Handle, CancelId);
            _cancelRegistered = false;
        }
        return _cancelRegistered;
    }

    private nint ProcessMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt64() == CancelId && _cancelRegistered)
        {
            handled = true;
            CancelRequested?.Invoke();
            return 0;
        }
        if (message == WmHotkey && wParam.ToInt64() == ScreenId && _screenRegistered)
        {
            handled = true;
            ScreenRequested?.Invoke();
            return 0;
        }
        if (message != WmHotkey || wParam.ToInt64() != HotkeyId || !_registered)
            return 0;

        handled = true;
        var chordDown = IsChordDown();
        if (!chordDown && !_controller.IsHeld)
            Tapped?.Invoke();
        else if (_controller.Press(chordDown))
            _releaseTimer.Start();
        return 0;
    }

    private void CheckRelease(object? sender, EventArgs e)
    {
        if (_controller.UpdateChord(IsChordDown()))
            _releaseTimer.Stop();
    }

    private static bool IsChordDown() =>
        IsDown(VkMenu) && IsDown(VkX);

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SetCancelEnabled(false);
        _releaseTimer.Stop();
        _releaseTimer.Tick -= CheckRelease;
        _controller.Cancel();
        if (_registered && !_source.IsDisposed)
        {
            UnregisterHotKey(_source.Handle, HotkeyId);
            if (_screenRegistered) UnregisterHotKey(_source.Handle, ScreenId);
            _source.RemoveHook(ProcessMessage);
            _registered = false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}


