using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace BaroWindowHelper;

public sealed class WindowInfo(IntPtr handle, int processId, Rectangle clientScreenRect, Rectangle windowScreenRect, bool isMinimized)
{
    public IntPtr Handle { get; } = handle;
    public int ProcessId { get; } = processId;
    public Rectangle ClientScreenRect { get; } = clientScreenRect;
    public Rectangle WindowScreenRect { get; } = windowScreenRect;
    public bool IsMinimized { get; } = isMinimized;
}

public static class BaroWindow
{
    public static WindowInfo? FindMainWindow()
    {
        DesktopContext.EnsureDpiAwareness();

        Process[] processes = Process.GetProcessesByName("Barotrauma");
        if (processes.Length == 0)
        {
            return null;
        }

        var pids = new HashSet<int>();
        foreach (Process p in processes)
        {
            pids.Add(p.Id);
            p.Dispose();
        }

        WindowInfo? bestNormal = null;
        long bestNormalArea = -1;
        WindowInfo? bestFallback = null;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            NativeMethods.GetWindowThreadProcessId(hWnd, out uint rawPid);
            int pid = unchecked((int)rawPid);
            if (!pids.Contains(pid) || !NativeMethods.IsWindowVisible(hWnd))
            {
                return true;
            }

            bool isMinimized = NativeMethods.IsIconic(hWnd);
            Rectangle winRect = GetWindowBounds(hWnd);
            Rectangle clientRect = GetClientBounds(hWnd, winRect);

            var info = new WindowInfo(hWnd, pid, clientRect, winRect, isMinimized);
            if (!isMinimized && clientRect.Width > 100 && clientRect.Height > 100)
            {
                long area = (long)clientRect.Width * clientRect.Height;
                if (area > bestNormalArea)
                {
                    bestNormalArea = area;
                    bestNormal = info;
                }
            }
            else
            {
                bestFallback ??= info;
            }

            return true;
        }, IntPtr.Zero);

        return bestNormal ?? bestFallback;
    }

    public static bool FocusWindow(IntPtr hwnd, int settleMs = 120)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (NativeMethods.IsIconic(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        }

        IntPtr fg = NativeMethods.GetForegroundWindow();
        uint fgTid = fg != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fg, out _) : 0;
        uint curTid = NativeMethods.GetCurrentThreadId();
        bool attached = false;

        try
        {
            if (fgTid != 0 && fgTid != curTid)
            {
                attached = NativeMethods.AttachThreadInput(curTid, fgTid, fAttach: true);
            }

            NativeMethods.AllowSetForegroundWindow(-1);
            NativeMethods.SetForegroundWindow(hwnd);
            NativeMethods.BringWindowToTop(hwnd);
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(curTid, fgTid, fAttach: false);
            }
        }

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 500)
        {
            if (NativeMethods.GetForegroundWindow() == hwnd)
            {
                break;
            }
            Thread.Sleep(20);
        }

        if (settleMs > 0)
        {
            Thread.Sleep(settleMs);
        }

        return NativeMethods.GetForegroundWindow() == hwnd;
    }

    private static Rectangle GetWindowBounds(IntPtr hwnd)
    {
        if (NativeMethods.DwmGetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
            out NativeMethods.RECT dwmRect,
            Marshal.SizeOf<NativeMethods.RECT>()) == 0)
        {
            int w = Math.Max(0, dwmRect.Right - dwmRect.Left);
            int h = Math.Max(0, dwmRect.Bottom - dwmRect.Top);
            if (w > 0 && h > 0)
            {
                return new Rectangle(dwmRect.Left, dwmRect.Top, w, h);
            }
        }

        if (NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT winRect))
        {
            return new Rectangle(
                winRect.Left,
                winRect.Top,
                Math.Max(0, winRect.Right - winRect.Left),
                Math.Max(0, winRect.Bottom - winRect.Top));
        }

        return Rectangle.Empty;
    }

    private static Rectangle GetClientBounds(IntPtr hwnd, Rectangle fallback)
    {
        if (!NativeMethods.GetClientRect(hwnd, out NativeMethods.RECT client))
        {
            return fallback;
        }

        int width = Math.Max(0, client.Right - client.Left);
        int height = Math.Max(0, client.Bottom - client.Top);
        if (width <= 0 || height <= 0)
        {
            return fallback;
        }

        var topLeft = new NativeMethods.POINT { X = 0, Y = 0 };
        if (!NativeMethods.ClientToScreen(hwnd, ref topLeft))
        {
            return fallback;
        }

        return new Rectangle(topLeft.X, topLeft.Y, width, height);
    }
}