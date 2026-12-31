using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace BaroWindowHelper;

public sealed class OcrLineInfo(string text, Rectangle bounds)
{
    public string Text { get; } = text;
    public Rectangle Bounds { get; } = bounds;
}

public sealed class OcrSnapshot(bool ocrAvailable, IReadOnlyList<OcrLineInfo> lines, string fullText)
{
    public bool OcrAvailable { get; } = ocrAvailable;
    public IReadOnlyList<OcrLineInfo> Lines { get; } = lines;
    public string FullText { get; } = fullText;
}

public static class WindowOcr
{
    private static readonly Lazy<OcrEngine?> Engine = new(CreateEngine);

    private static OcrEngine? CreateEngine()
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine != null)
            {
                return engine;
            }

            return OcrEngine.TryCreateFromLanguage(new Language("en-US"));
        }
        catch
        {
            return null;
        }
    }

    public static OcrSnapshot Recognize(Bitmap bitmap)
    {
        OcrEngine? engine = Engine.Value;
        if (engine == null)
        {
            return new OcrSnapshot(ocrAvailable: false, [], string.Empty);
        }

        uint maxDim = OcrEngine.MaxImageDimension;
        double scale = 1.0;
        Bitmap? scaledBitmap = null;
        Bitmap target = bitmap;

        if (bitmap.Width > maxDim || bitmap.Height > maxDim)
        {
            scale = Math.Min((double)maxDim / bitmap.Width, (double)maxDim / bitmap.Height);
            int newW = Math.Max(1, (int)Math.Round(bitmap.Width * scale, MidpointRounding.ToEven));
            int newH = Math.Max(1, (int)Math.Round(bitmap.Height * scale, MidpointRounding.ToEven));
            scaledBitmap = new Bitmap(newW, newH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(scaledBitmap))
            {
                g.DrawImage(bitmap, 0, 0, newW, newH);
            }
            target = scaledBitmap;
        }

        try
        {
            using SoftwareBitmap sb = ToSoftwareBitmap(target);
            IAsyncOperation<OcrResult> op = engine.RecognizeAsync(sb);
            using (var done = new ManualResetEventSlim(initialState: false))
            {
                op.Completed = (_, _) => done.Set();
                if (op.Status == AsyncStatus.Started)
                {
                    done.Wait(5000);
                }
            }
            OcrResult result = op.GetResults();

            var lines = new List<OcrLineInfo>(result.Lines.Count);
            double invScale = 1.0 / scale;

            foreach (OcrLine line in result.Lines)
            {
                if (line.Words.Count == 0)
                {
                    continue;
                }

                double minX = double.MaxValue;
                double minY = double.MaxValue;
                double maxX = double.MinValue;
                double maxY = double.MinValue;

                foreach (OcrWord word in line.Words)
                {
                    var r = word.BoundingRect;
                    if (r.X < minX)
                    {
                        minX = r.X;
                    }

                    if (r.Y < minY)
                    {
                        minY = r.Y;
                    }

                    if (r.X + r.Width > maxX)
                    {
                        maxX = r.X + r.Width;
                    }

                    if (r.Y + r.Height > maxY)
                    {
                        maxY = r.Y + r.Height;
                    }
                }

                var bounds = new Rectangle(
                    (int)Math.Round(minX * invScale, MidpointRounding.ToEven),
                    (int)Math.Round(minY * invScale, MidpointRounding.ToEven),
                    Math.Max(1, (int)Math.Round((maxX - minX) * invScale, MidpointRounding.ToEven)),
                    Math.Max(1, (int)Math.Round((maxY - minY) * invScale, MidpointRounding.ToEven)));

                lines.Add(new OcrLineInfo(line.Text, bounds));
            }

            return new OcrSnapshot(ocrAvailable: true, lines, result.Text ?? string.Empty);
        }
        finally
        {
            scaledBitmap?.Dispose();
        }
    }

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = bitmap.Width * 4;
            byte[] pixels = new byte[rowBytes * bitmap.Height];
            if (data.Stride == rowBytes)
            {
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            }
            else
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * rowBytes, rowBytes);
                }
            }

            // BitmapAlphaMode.Ignore is essential: GDI/PrintWindow often leaves alpha as 0x00.
            using var writer = new DataWriter();
            writer.WriteBytes(pixels);
            IBuffer buffer = writer.DetachBuffer();
            var sb = new SoftwareBitmap(BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Ignore);
            sb.CopyFromBuffer(buffer);
            return sb;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}