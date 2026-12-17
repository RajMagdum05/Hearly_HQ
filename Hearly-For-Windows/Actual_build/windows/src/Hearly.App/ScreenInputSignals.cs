using System.Runtime.InteropServices;

namespace Hearly.App;

internal sealed class ScreenInputSignals : IDisposable
{
    private readonly HookCallback _keyboardCallback, _mouseCallback;
    private readonly nint _target;
    private readonly Action<ScreenCaptureReason> _signal;
    private nint _keyboard, _mouse;

    internal ScreenInputSignals(nint target, Action<ScreenCaptureReason> signal)
    {
        _target = target;
        _signal = signal;
        _keyboardCallback = OnKeyboard;
        _mouseCallback = OnMouse;
        var module = GetModuleHandle(null);
        _keyboard = SetWindowsHookEx(13, _keyboardCallback, module, 0);
        _mouse = SetWindowsHookEx(14, _mouseCallback, module, 0);
    }

    private nint OnKeyboard(int code, nint message, nint payload)
    {
        // The payload contains the keyboard input. Only the message kind is needed.
        if (code >= 0 && message == 0x0100 && GetForegroundWindow() == _target)
            _signal(ScreenCaptureReason.TypingPaused);
        return CallNextHookEx(0, code, message, payload);
    }

    private nint OnMouse(int code, nint message, nint payload)
    {
        // Only a wheel event over the selected top-level window is relevant.
        if (code >= 0 && (message == 0x020A || message == 0x020E))
        {
            var point = Marshal.PtrToStructure<Point>(payload);
            if (GetAncestor(WindowFromPoint(point), 2) == _target)
                _signal(ScreenCaptureReason.ScrollSettled);
        }
        return CallNextHookEx(0, code, message, payload);
    }

    public void Dispose()
    {
        if (_keyboard != 0) UnhookWindowsHookEx(_keyboard);
        if (_mouse != 0) UnhookWindowsHookEx(_mouse);
        _keyboard = _mouse = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { internal int X, Y; }
    private delegate nint HookCallback(int code, nint message, nint payload);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SetWindowsHookEx(int kind, HookCallback hook, nint instance, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint payload);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
