using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;

namespace BaroWindowHelper;

[SupportedOSPlatform("windows")]
public static class WindowCapture
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private sealed class CaptureResult
    {
        public bool Captured { get; set; }
        public string? Path { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int? Pid { get; set; }
        public bool ClientOnly { get; set; }
        public string? Method { get; set; }
        public string? Error { get; set; }
    }

    public static Bitmap? CaptureBitmap(
        WindowInfo window,
        bool clientOnly,
        bool allowScreenFallback,
        out bool isBlank,
        out string method)
    {
        isBlank = true;
        method = "none";

        Rectangle targetRect = clientOnly ? window.ClientScreenRect : window.WindowScreenRect;
        if (targetRect.Width <= 0 || targetRect.Height <= 0)
        {
            return null;
        }

        if (clientOnly)
        {
            Bitmap? clientBmp = TryPrintWindow(window.Handle, targetRect.Width, targetRect.Height, NativeMethods.PW_CLIENTONLY | NativeMethods.PW_RENDERFULLCONTENT);
            if (clientBmp != null)
            {
                if (!IsBitmapBlank(clientBmp))
                {
                    isBlank = false;
                    method = "PrintWindowClient";
                    return clientBmp;
                }
                clientBmp.Dispose();
            }

            // Fallback: print full window and crop to client area.
            if (window.WindowScreenRect.Width > 0 && window.WindowScreenRect.Height > 0)
            {
                using Bitmap? fullBmp = TryPrintWindow(window.Handle, window.WindowScreenRect.Width, window.WindowScreenRect.Height, NativeMethods.PW_RENDERFULLCONTENT);
                if (fullBmp != null && !IsBitmapBlank(fullBmp))
                {
                    int cropX = Math.Max(0, targetRect.Left - window.WindowScreenRect.Left);
                    int cropY = Math.Max(0, targetRect.Top - window.WindowScreenRect.Top);
                    int cropW = Math.Min(targetRect.Width, fullBmp.Width - cropX);
                    int cropH = Math.Min(targetRect.Height, fullBmp.Height - cropY);
                    if (cropW > 0 && cropH > 0)
                    {
                        var cropped = new Bitmap(cropW, cropH, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(cropped))
                        {
                            g.DrawImage(fullBmp, new Rectangle(0, 0, cropW, cropH), new Rectangle(cropX, cropY, cropW, cropH), GraphicsUnit.Pixel);
                        }
                        isBlank = false;
                        method = "PrintWindowCropped";
                        return cropped;
                    }
                }
            }
        }
        else
        {
            Bitmap? winBmp = TryPrintWindow(window.Handle, targetRect.Width, targetRect.Height, NativeMethods.PW_RENDERFULLCONTENT);
            if (winBmp != null)
            {
                if (!IsBitmapBlank(winBmp))
                {
                    isBlank = false;
                    method = "PrintWindowFull";
                    return winBmp;
                }
                winBmp.Dispose();
            }
        }

        if (allowScreenFallback)
        {
            Bitmap screenBmp = CaptureFromScreen(targetRect);
            isBlank = IsBitmapBlank(screenBmp);
            method = "CopyFromScreen";
            return screenBmp;
        }

        return null;
    }

    public static string CaptureToFileJson(string outPath, bool focusWindow, bool clientOnly)
    {
        DesktopContext.EnsureDpiAwareness();

        var result = new CaptureResult
        {
            Captured = false,
            Path = outPath,
            ClientOnly = clientOnly
        };

        WindowInfo? window = BaroWindow.FindMainWindow();
        if (window == null)
        {
            result.Error = "Barotrauma process or visible window not found";
            return SerializeJson(result);
        }

        result.Pid = window.ProcessId;

        if (focusWindow || window.IsMinimized)
        {
            BaroWindow.FocusWindow(window.Handle);
            window = BaroWindow.FindMainWindow() ?? window;
        }

        using Bitmap? bmp = CaptureBitmap(window, clientOnly, allowScreenFallback: focusWindow, out bool isBlank, out string method);
        result.Method = method;

        if (bmp == null)
        {
            result.Error = "Failed to capture Barotrauma window";
            return SerializeJson(result);
        }

        string? dir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        bmp.Save(outPath, ImageFormat.Png);
        result.Captured = File.Exists(outPath);
        result.Width = bmp.Width;
        result.Height = bmp.Height;
        if (isBlank)
        {
            result.Error = "Captured image appears blank";
        }

        return SerializeJson(result);
    }

    private static Bitmap? TryPrintWindow(IntPtr hwnd, int width, int height, uint flags)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        bool ok;
        using (var g = Graphics.FromImage(bmp))
        {
            IntPtr hdc = g.GetHdc();
            try
            {
                ok = NativeMethods.PrintWindow(hwnd, hdc, flags);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }

        if (!ok)
        {
            bmp.Dispose();
            return null;
        }

        return bmp;
    }

    private static Bitmap CaptureFromScreen(Rectangle rect)
    {
        var bmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size);
        return bmp;
    }

    private static bool IsBitmapBlank(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            int bytes = stride * bmp.Height;
            byte[] buffer = new byte[bytes];
            Marshal.Copy(data.Scan0, buffer, 0, bytes);

            int stepX = Math.Max(1, bmp.Width / 8);
            int stepY = Math.Max(1, bmp.Height / 8);

            for (int y = stepY / 2; y < bmp.Height; y += stepY)
            {
                int rowOffset = y * stride;
                for (int x = stepX / 2; x < bmp.Width; x += stepX)
                {
                    int idx = rowOffset + x * 4;
                    byte b = buffer[idx];
                    byte g = buffer[idx + 1];
                    byte r = buffer[idx + 2];
                    if (r > 4 || g > 4 || b > 4)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    internal static string SerializeJson<T>(T value)
    {
        return JsonSerializer.Serialize(value, JsonOptions);
    }
}