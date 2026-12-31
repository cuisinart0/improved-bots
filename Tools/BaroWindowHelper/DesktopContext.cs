using System;
using System.Text;

namespace BaroWindowHelper;

public static class DesktopContext
{
    private static int _dpiInitialized;

    /// <summary>
    /// Enables per-monitor DPI awareness once so window/client coordinates match physical pixels.
    /// </summary>
    public static void EnsureDpiAwareness()
    {
        if (System.Threading.Interlocked.Exchange(ref _dpiInitialized, 1) == 1)
        {
            return;
        }

        try
        {
            if (!NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
            {
                NativeMethods.SetProcessDPIAware();
            }
        }
        catch
        {
            try
            {
                NativeMethods.SetProcessDPIAware();
            }
            catch
            {
                // Ignore on older OS / restricted contexts.
            }
        }
    }

    public static string GetWindowStationName()
    {
        return GetUserObjectName(NativeMethods.GetProcessWindowStation());
    }

    public static string GetDesktopName()
    {
        return GetUserObjectName(NativeMethods.GetThreadDesktop(NativeMethods.GetCurrentThreadId()));
    }

    public static bool IsInteractiveDefaultDesktop()
    {
        return string.Equals(GetWindowStationName(), "WinSta0", StringComparison.OrdinalIgnoreCase)
            && string.Equals(GetDesktopName(), "Default", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetUserObjectName(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return string.Empty;
        }

        NativeMethods.GetUserObjectInformationW(handle, NativeMethods.UOI_NAME, pvInfo: null, 0, out int needed);
        if (needed <= 0)
        {
            return string.Empty;
        }

        byte[] buffer = new byte[needed];
        if (!NativeMethods.GetUserObjectInformationW(handle, NativeMethods.UOI_NAME, buffer, needed, out _))
        {
            return string.Empty;
        }

        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }
}