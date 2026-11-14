using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace BAndroidVisor;

internal static class NativeWindow
{
    private const int Style = -16;
    private const long Child = 0x40000000, Popup = 0x80000000, Caption = 0x00C00000, ThickFrame = 0x00040000;
    private delegate bool EnumCallback(nint hwnd, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetParent(nint child, nint parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool PostMessage(nint hwnd, uint message, nint wparam, nint lparam);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("shell32.dll")] private static extern void DragAcceptFiles(nint hwnd, bool accept);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint hwnd, ref Point point);

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct KeyboardInput
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, KeyboardInput[] inputs, int size);
    public static void PasteClipboard(nint window)
    {
        if (window == 0 || !IsWindow(window)) throw new InvalidOperationException("El visor no está conectado.");
        if (new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0))
            throw new InvalidOperationException("Suelta Ctrl, Alt, Mayús y Windows y pulsa Pegar de nuevo.");
        SetForegroundWindow(window);
        if (GetForegroundWindow() != window) throw new InvalidOperationException("No se pudo enfocar el dispositivo.");
        // scrcpy Alt+V explicitly syncs and pastes Unicode, even with autosync off.
        // No clipboard text enters command lines, shell input or application logs.
        KeyboardInput[] keys = [new() { Type = 1, Key = 0xA4 }, new() { Type = 1, Key = 0x56 },
            new() { Type = 1, Key = 0x56, Flags = 2 }, new() { Type = 1, Key = 0xA4, Flags = 2 }];
        if (SendInput(4, keys, Marshal.SizeOf<KeyboardInput>()) != 4)
        {
            SendInput(2, keys[2..], Marshal.SizeOf<KeyboardInput>());
            throw new InvalidOperationException("Windows rechazó el atajo de pegado.");
        }
    }
    public static void Forget(nint window) => ExtendedStyles.Remove(window);

    public static void DisableFileDrop(nint window) => DragAcceptFiles(window, false);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SendMessageTimeout(nint hwnd, uint message, nint wparam, nint lparam, uint flags, uint timeout, out nint result);
    public static void ApplyBranding(nint window)
    {
        SendMessageTimeout(window, 0x0080, 0, Branding.SmallIcon.Handle, 2, 1000, out _);
        SendMessageTimeout(window, 0x0080, 1, Branding.AppIcon.Handle, 2, 1000, out _);
    }

    public static nint Find(int processId, string title)
    {
        nint result = 0;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid != processId) return true;
            var text = new StringBuilder(512);
            GetWindowText(hwnd, text, text.Capacity);
            if (text.ToString() != title) return true;
            result = hwnd;
            return false;
        }, 0);
        return result;
    }

    private static readonly Dictionary<nint, nint> ExtendedStyles = [];
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);

    public static long Embed(nint window, Control host)
    {
        var original = GetWindowLongPtr(window, Style).ToInt64();
        ExtendedStyles[window] = GetWindowLongPtr(window, -20);
        var owner = host.FindForm() ?? throw new InvalidOperationException("Falta la ventana principal.");
        // SDL requires a foreground top-level HWND for keyboard input. Keep an owned,
        // borderless native window aligned with the viewport instead of SetParent.
        Marshal.SetLastPInvokeError(0);
        SetWindowLongPtr(window, -8, owner.Handle);
        var error = Marshal.GetLastWin32Error();
        if (error != 0) throw new Win32Exception(error);
        SetWindowLongPtr(window, Style, (nint)((original & ~(Child | Caption | ThickFrame)) | Popup));
        SetWindowLongPtr(window, -20, (nint)((ExtendedStyles[window].ToInt64() & ~0x00040000L) | 0x00000080L));
        DragAcceptFiles(window, false);
        Fit(window, host);
        return original;
    }

    public static void Fit(nint window, Control host)
    {
        if (window == 0 || !IsWindow(window)) return;
        var owner = host.FindForm();
        if (!host.Visible || owner == null || owner.WindowState == FormWindowState.Minimized)
        {
            if (IsWindowVisible(window)) ShowWindow(window, 0);
            return;
        }
        var point = host.PointToScreen(System.Drawing.Point.Empty);
        var width = Math.Max(1, host.ClientSize.Width);
        var height = Math.Max(1, host.ClientSize.Height);
        if (!GetWindowRect(window, out var rect) || rect.Left != point.X || rect.Top != point.Y || rect.Right - rect.Left != width || rect.Bottom - rect.Top != height)
            SetWindowPos(window, 0, point.X, point.Y, width, height, 0x0014 | 0x0020 | 0x0200);
        if (!IsWindowVisible(window)) ShowWindow(window, 4);
    }

    public static void Detach(nint window, long originalStyle)
    {
        if (!IsWindow(window)) return;
        SetWindowLongPtr(window, -8, 0);
        SetWindowLongPtr(window, Style, (nint)originalStyle);
        if (ExtendedStyles.Remove(window, out var originalExtended)) SetWindowLongPtr(window, -20, originalExtended);
        SetWindowPos(window, 0, 100, 100, 480, 800, 0x0014 | 0x0020);
        ShowWindow(window, 5);
    }
}
