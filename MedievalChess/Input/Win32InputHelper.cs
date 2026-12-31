using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace MedievalChess.Input;

internal static class Win32InputHelper
{
    public const ushort VkReturn = 0x0D;
    public const ushort VkEscape = 0x1B;
    public const ushort VkUp = 0x26;
    public const ushort VkDown = 0x28;

    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;

    private const uint MouseEventFLeftDown = 0x0002;
    private const uint MouseEventFLeftUp = 0x0004;
    private const uint MouseEventFRightDown = 0x0008;
    private const uint MouseEventFRightUp = 0x0010;
    private const uint MouseEventFWheel = 0x0800;

    private const uint KeyEventFKeyUp = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputRecord
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeybdInput Keyboard;
        [FieldOffset(0)] public HardwareInput Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint DwFlags;
        public uint Time;
        public nint DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort WVk;
        public ushort WScan;
        public uint DwFlags;
        public uint Time;
        public nint DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint UMsg;
        public ushort WParamL;
        public ushort WParamH;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, InputRecord[] pInputs, int cbSize);

    public static NativePoint GetCursorPosition()
    {
        GetCursorPos(out NativePoint pt);
        return pt;
    }

    public static bool TryGetWindowClientScreenBounds(Window window, out int left, out int top, out int right, out int bottom)
    {
        if (window.Content is FrameworkElement root && root.ActualWidth > 1 && root.ActualHeight > 1)
        {
            Point topLeft = root.PointToScreen(new Point(0, 0));
            Point bottomRight = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));

            left = (int)Math.Round(topLeft.X);
            top = (int)Math.Round(topLeft.Y);
            right = Math.Max(left + 1, (int)Math.Round(bottomRight.X) - 1);
            bottom = Math.Max(top + 1, (int)Math.Round(bottomRight.Y) - 1);
            return true;
        }

        left = top = right = bottom = 0;
        return false;
    }

    public static NativePoint MoveCursorClamped(Window window, int deltaX, int deltaY)
    {
        NativePoint current = GetCursorPosition();
        int targetX = current.X + deltaX;
        int targetY = current.Y + deltaY;

        if (TryGetWindowClientScreenBounds(window, out int left, out int top, out int right, out int bottom))
        {
            targetX = Math.Clamp(targetX, left, right);
            targetY = Math.Clamp(targetY, top, bottom);
        }

        SetCursorPos(targetX, targetY);
        return new NativePoint { X = targetX, Y = targetY };
    }

    public static NativePoint CenterCursorInWindow(Window window)
    {
        if (!TryGetWindowClientScreenBounds(window, out int left, out int top, out int right, out int bottom))
            return GetCursorPosition();

        int cx = (left + right) / 2;
        int cy = (top + bottom) / 2;
        SetCursorPos(cx, cy);
        return new NativePoint { X = cx, Y = cy };
    }

    public static double GetDpiScale(Window window)
    {
        try
        {
            return VisualTreeHelper.GetDpi(window).DpiScaleX;
        }
        catch
        {
            return 1.0;
        }
    }

    public static void SendLeftMouse(bool down) =>
        SendMouseFlags(down ? MouseEventFLeftDown : MouseEventFLeftUp, 0);

    public static void SendRightMouse(bool down) =>
        SendMouseFlags(down ? MouseEventFRightDown : MouseEventFRightUp, 0);

    public static void SendMouseWheel(int wheelDelta) =>
        SendMouseFlags(MouseEventFWheel, unchecked((uint)wheelDelta));

    public static void SendKeyTap(ushort virtualKey)
    {
        var inputs = new[]
        {
            new InputRecord
            {
                Type = InputKeyboard,
                Union = new InputUnion
                {
                    Keyboard = new KeybdInput { WVk = virtualKey, DwFlags = 0 }
                }
            },
            new InputRecord
            {
                Type = InputKeyboard,
                Union = new InputUnion
                {
                    Keyboard = new KeybdInput { WVk = virtualKey, DwFlags = KeyEventFKeyUp }
                }
            }
        };

        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<InputRecord>());
    }

    private static void SendMouseFlags(uint flags, uint mouseData)
    {
        var inputs = new[]
        {
            new InputRecord
            {
                Type = InputMouse,
                Union = new InputUnion
                {
                    Mouse = new MouseInput
                    {
                        DwFlags = flags,
                        MouseData = mouseData
                    }
                }
            }
        };

        _ = SendInput(1, inputs, Marshal.SizeOf<InputRecord>());
    }
}