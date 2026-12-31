using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace BaroWindowHelper;

public static class WindowInput
{
    public const ushort VkSpace = 0x20;

    public static void SendKey(ushort vkCode, int holdMs = 70)
    {
        ushort scan = (ushort)NativeMethods.MapVirtualKey(vkCode, NativeMethods.MAPVK_VK_TO_VSC);

        var down = new NativeMethods.INPUT
        {
            Type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vkCode,
                    wScan = scan,
                    dwFlags = 0
                }
            }
        };

        var up = new NativeMethods.INPUT
        {
            Type = NativeMethods.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vkCode,
                    wScan = scan,
                    dwFlags = NativeMethods.KEYEVENTF_KEYUP
                }
            }
        };

        int size = Marshal.SizeOf<NativeMethods.INPUT>();
        NativeMethods.SendInput(1, [down], size);
        Thread.Sleep(holdMs);
        NativeMethods.SendInput(1, [up], size);
    }

    public static void ClickClientPoint(IntPtr hwnd, int clientX, int clientY, bool restoreCursor = true)
    {
        bool hasPrevPos = NativeMethods.GetCursorPos(out NativeMethods.POINT prevPos);

        var pt = new NativeMethods.POINT { X = clientX, Y = clientY };
        NativeMethods.ClientToScreen(hwnd, ref pt);

        NativeMethods.SetCursorPos(pt.X, pt.Y);
        SendMouseMoveAbsolute(pt.X, pt.Y);
        Thread.Sleep(60);

        SendMouseButton(NativeMethods.MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(70);
        SendMouseButton(NativeMethods.MOUSEEVENTF_LEFTUP);
        Thread.Sleep(30);

        if (restoreCursor && hasPrevPos)
        {
            NativeMethods.SetCursorPos(prevPos.X, prevPos.Y);
        }
    }

    private static void SendMouseMoveAbsolute(int screenX, int screenY)
    {
        int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int vw = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN));
        int vh = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

        int normX = (int)Math.Round(((screenX - vx) * 65535.0) / Math.Max(1, vw - 1), MidpointRounding.ToEven);
        int normY = (int)Math.Round(((screenY - vy) * 65535.0) / Math.Max(1, vh - 1), MidpointRounding.ToEven);

        var move = new NativeMethods.INPUT
        {
            Type = NativeMethods.INPUT_MOUSE,
            U = new NativeMethods.InputUnion
            {
                mi = new NativeMethods.MOUSEINPUT
                {
                    dx = normX,
                    dy = normY,
                    dwFlags = NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE | NativeMethods.MOUSEEVENTF_VIRTUALDESK
                }
            }
        };

        NativeMethods.SendInput(1, [move], Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static void SendMouseButton(uint flag)
    {
        var input = new NativeMethods.INPUT
        {
            Type = NativeMethods.INPUT_MOUSE,
            U = new NativeMethods.InputUnion
            {
                mi = new NativeMethods.MOUSEINPUT
                {
                    dwFlags = flag
                }
            }
        };

        NativeMethods.SendInput(1, [input], Marshal.SizeOf<NativeMethods.INPUT>());
    }
}