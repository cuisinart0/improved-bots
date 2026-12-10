using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;

namespace BaroWindowHelper
{
    [SupportedOSPlatform("windows")]
    public static class BaroLauncher
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(1)
        };

        private sealed class HealthResponse
        {
            public string? Status { get; set; }
        }

        public sealed class BridgeStatus
        {
            public string? Target { get; set; }
            public bool LoadingScreenOpen { get; set; }
            public bool IsSingleplayer { get; set; }
            public bool HasSession { get; set; }
            public bool IsRunning { get; set; }
            public double RoundDuration { get; set; }
            public int CharacterCount { get; set; }
        }

        private sealed class LaunchResult
        {
            public bool Ready { get; set; }
            public double ElapsedSeconds { get; set; }
            public int? Pid { get; set; }
            public string LastScreenState { get; set; } = "Unknown";
            public List<string> ActionsTaken { get; set; } = new List<string>();
            public List<string>? LastOcrLines { get; set; }
            public BridgeStatus? Status { get; set; }
        }

        public static string LaunchAndWaitJson(
            bool restart,
            int timeoutSeconds,
            string healthUrl,
            string statusUrl,
            string screenshotOnFail)
        {
            DesktopContext.EnsureDpiAwareness();
            if (!IsSteamRunning())
            {
                throw new InvalidOperationException("Steam is not running. Start Steam before launching Barotrauma.");
            }

            var sw = Stopwatch.StartNew();
            var actionsTaken = new List<string>();
            string lastScreenState = "Starting";
            List<string> lastOcrLines = new List<string>();

            if (restart)
            {
                StopBarotraumaProcesses();
            }
            else
            {
                if (TryGetHealthyStatus(healthUrl, statusUrl, out BridgeStatus? quickStatus) &&
                    quickStatus != null &&
                    !quickStatus.LoadingScreenOpen)
                {
                    return WindowCapture.SerializeJson(new LaunchResult
                    {
                        Ready = true,
                        ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1),
                        Pid = GetBaroPid(),
                        LastScreenState = "Ready",
                        ActionsTaken = actionsTaken,
                        Status = quickStatus
                    });
                }
            }

            if (GetBaroPid() == null)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"steam://rungameid/602960\"")
                {
                    UseShellExecute = false
                });
                actionsTaken.Add("LaunchedViaSteam");
            }

            bool ready = false;
            BridgeStatus? finalStatus = null;

            double firstWindowSeenAt = -1;
            double firstBlankAt = -1;
            double lastModClickAt = -10;
            double lastAnyKeyAt = -10;
            double lastSplashSkipAt = -10;
            double lastFallbackKeyAt = -10;
            double lastFallbackClickAt = -10;
            double bridgeFirstSeenAt = -1;
            bool sentLoadingClearSpace = false;

            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                double now = sw.Elapsed.TotalSeconds;

                if (TryGetHealthyStatus(healthUrl, statusUrl, out BridgeStatus? currentStatus))
                {
                    if (bridgeFirstSeenAt < 0)
                    {
                        bridgeFirstSeenAt = now;
                    }

                    if (currentStatus != null && !currentStatus.LoadingScreenOpen)
                    {
                        ready = true;
                        finalStatus = currentStatus;
                        lastScreenState = "Ready";
                        break;
                    }

                    // DebugBridge is up and sets waitForKeyHit = false on GameMain.Update; give it ~1.5s.
                    if (now - bridgeFirstSeenAt >= 1.5 && !sentLoadingClearSpace)
                    {
                        WindowInfo? w = BaroWindow.FindMainWindow();
                        if (w != null)
                        {
                            BaroWindow.FocusWindow(w.Handle);
                            WindowInput.SendKey(WindowInput.VkSpace);
                            actionsTaken.Add("SpaceToClearLoadingScreen");
                        }
                        sentLoadingClearSpace = true;
                    }
                    else if (now - bridgeFirstSeenAt >= 3.0)
                    {
                        ready = true;
                        finalStatus = currentStatus;
                        lastScreenState = "Ready";
                        break;
                    }

                    Thread.Sleep(250);
                    continue;
                }

                WindowInfo? window = BaroWindow.FindMainWindow();
                if (window == null)
                {
                    lastScreenState = "WaitingForWindow";
                    Thread.Sleep(400);
                    continue;
                }

                if (firstWindowSeenAt < 0)
                {
                    firstWindowSeenAt = now;
                }

                if (window.IsMinimized)
                {
                    BaroWindow.FocusWindow(window.Handle);
                    window = BaroWindow.FindMainWindow() ?? window;
                    actionsTaken.Add("RestoredMinimizedWindow");
                }

                bool allowScreenFallback = firstBlankAt >= 0 && (now - firstBlankAt) >= 3.0;
                if (allowScreenFallback)
                {
                    BaroWindow.FocusWindow(window.Handle);
                }

                using Bitmap? bmp = WindowCapture.CaptureBitmap(
                    window,
                    clientOnly: true,
                    allowScreenFallback: allowScreenFallback,
                    out bool isBlank,
                    out _);

                if (bmp == null || isBlank)
                {
                    if (firstBlankAt < 0)
                    {
                        firstBlankAt = now;
                    }
                    lastScreenState = "BlankFrame";
                    Thread.Sleep(400);
                    continue;
                }

                firstBlankAt = -1;
                OcrSnapshot ocr = WindowOcr.Recognize(bmp);
                lastOcrLines = new List<string>(ocr.Lines.Count);
                foreach (OcrLineInfo l in ocr.Lines)
                {
                    lastOcrLines.Add(l.Text);
                }

                if (!ocr.OcrAvailable)
                {
                    lastScreenState = "OcrUnavailable";
                    if (now >= 8.0 && (now - lastFallbackKeyAt) >= 6.0)
                    {
                        BaroWindow.FocusWindow(window.Handle);
                        WindowInput.SendKey(WindowInput.VkSpace);
                        lastFallbackKeyAt = now;
                        actionsTaken.Add("FallbackSpace");
                    }
                    else if (now >= 10.0 && (now - lastFallbackClickAt) >= 6.0)
                    {
                        BaroWindow.FocusWindow(window.Handle);
                        WindowInput.ClickClientPoint(
                            window.Handle,
                            window.ClientScreenRect.Width / 2,
                            (int)(window.ClientScreenRect.Height * 0.67));
                        lastFallbackClickAt = now;
                        actionsTaken.Add("FallbackClick");
                    }

                    Thread.Sleep(400);
                    continue;
                }

                if (TryFindModApprovalButton(ocr, out OcrLineInfo? approveLine, out string? approveKind) && approveLine != null)
                {
                    lastScreenState = "ModApproval";
                    if ((now - lastModClickAt) >= 3.0)
                    {
                        int cx = approveLine.Bounds.Left + approveLine.Bounds.Width / 2;
                        int cy = approveLine.Bounds.Top + approveLine.Bounds.Height / 2;
                        BaroWindow.FocusWindow(window.Handle);
                        WindowInput.ClickClientPoint(window.Handle, cx, cy);
                        lastModClickAt = now;
                        actionsTaken.Add($"Click{approveKind}({cx},{cy})");
                    }
                }
                else if (IsPressAnyKeyScreen(ocr))
                {
                    lastScreenState = "PressAnyKey";
                    if ((now - lastAnyKeyAt) >= 2.0)
                    {
                        BaroWindow.FocusWindow(window.Handle);
                        WindowInput.SendKey(WindowInput.VkSpace);
                        lastAnyKeyAt = now;
                        actionsTaken.Add("SpaceForPressAnyKey");
                    }
                }
                else if (IsLoadingScreen(ocr))
                {
                    lastScreenState = "Loading";
                }
                else if (IsMainMenuScreen(ocr))
                {
                    lastScreenState = "MainMenu";
                }
                else if (ocr.Lines.Count == 0 && (now - firstWindowSeenAt) >= 2.5)
                {
                    lastScreenState = "SplashScreen";
                    if ((now - lastSplashSkipAt) >= 2.5)
                    {
                        BaroWindow.FocusWindow(window.Handle);
                        WindowInput.SendKey(WindowInput.VkSpace);
                        lastSplashSkipAt = now;
                        actionsTaken.Add("SpaceToSkipSplash");
                    }
                }
                else
                {
                    lastScreenState = "Unrecognized";
                }

                Thread.Sleep(400);
            }

            if (!ready && !string.IsNullOrWhiteSpace(screenshotOnFail))
            {
                WindowCapture.CaptureToFileJson(screenshotOnFail, focusWindow: true, clientOnly: false);
            }

            var output = new LaunchResult
            {
                Ready = ready,
                ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1),
                Pid = GetBaroPid(),
                LastScreenState = lastScreenState,
                ActionsTaken = actionsTaken,
                LastOcrLines = ready ? null : lastOcrLines,
                Status = finalStatus
            };

            return WindowCapture.SerializeJson(output);
        }

        private static bool TryFindModApprovalButton(OcrSnapshot ocr, out OcrLineInfo? match, out string? kind)
        {
            match = null;
            kind = null;

            OcrLineInfo? best = null;

            foreach (OcrLineInfo line in ocr.Lines)
            {
                string upper = line.Text.ToUpperInvariant();

                if ((upper.Contains("UNDERSTAND") && upper.Contains("RISK")) ||
                    (upper.Contains("ENABLE") && upper.Contains("THE") && upper.Contains("MOD")))
                {
                    if (best == null || line.Bounds.Top > best.Bounds.Top)
                    {
                        best = line;
                    }
                }
            }

            if (best != null)
            {
                match = best;
                kind = "VanillaModApproval";
                return true;
            }

            return false;
        }

        private static bool IsPressAnyKeyScreen(OcrSnapshot ocr)
        {
            foreach (OcrLineInfo line in ocr.Lines)
            {
                string upper = line.Text.ToUpperInvariant();
                if ((upper.Contains("PRESS") && upper.Contains("ANY") && upper.Contains("KEY")) ||
                    (upper.Contains("ANY") && upper.Contains("KEY") && upper.Contains("CONTINUE")))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsLoadingScreen(OcrSnapshot ocr)
        {
            foreach (OcrLineInfo line in ocr.Lines)
            {
                if (line.Text.Contains("LOADING", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMainMenuScreen(OcrSnapshot ocr)
        {
            string[] menuTerms =
            {
                "CAMPAIGN",
                "MULTIPLAYER",
                "SUBMARINE EDITOR",
                "CHARACTER EDITOR",
                "SETTINGS",
                "TUTORIAL",
                "QUIT"
            };

            string upper = ocr.FullText.ToUpperInvariant();
            int hits = 0;
            foreach (string term in menuTerms)
            {
                if (upper.Contains(term))
                {
                    hits++;
                    if (hits >= 2)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryGetHealthyStatus(string healthUrl, string statusUrl, out BridgeStatus? status)
        {
            status = null;
            try
            {
                string healthJson = Http.GetStringAsync(healthUrl).GetAwaiter().GetResult();
                var health = DeserializeJson<HealthResponse>(healthJson);
                if (health == null || !string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                string statusJson = Http.GetStringAsync(statusUrl).GetAwaiter().GetResult();
                status = DeserializeJson<BridgeStatus>(statusJson);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static T? DeserializeJson<T>(string json) where T : class
        {
            return JsonSerializer.Deserialize<T>(json, WindowCapture.JsonOptions);
        }

        private static bool IsSteamRunning()
        {
            Process[] procs = Process.GetProcessesByName("steam");
            bool running = procs.Length > 0;
            foreach (Process p in procs)
            {
                p.Dispose();
            }

            return running;
        }

        private static int? GetBaroPid()
        {
            Process[] procs = Process.GetProcessesByName("Barotrauma");
            if (procs.Length == 0)
            {
                return null;
            }

            int pid = procs[0].Id;
            foreach (Process p in procs)
            {
                p.Dispose();
            }

            return pid;
        }

        private static void StopBarotraumaProcesses()
        {
            Process[] procs = Process.GetProcessesByName("Barotrauma");
            foreach (Process p in procs)
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(5000);
                }
                catch
                {
                    // Ignore already-exited processes.
                }
                finally
                {
                    p.Dispose();
                }
            }
        }
    }
}
