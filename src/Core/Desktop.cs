using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace DeskRestore
{
    internal sealed class WindowTarget
    {
        internal DisplayInfo Display;
        internal string State;
        internal int X, Y, Width, Height;
    }

    public static class Desktop
    {
        public static Layout Capture()
        {
            var displays = NativeWindows.Displays();
            return new Layout
            {
                SavedUtc = DateTime.UtcNow,
                Displays = displays,
                Windows = NativeWindows.Enumerate(displays)
            };
        }

        // Work off the UI thread. The wait for any newly started apps is
        // shared by all apps, not multiplied by the number of windows.
        public static RestoreReport Restore(Layout layout, bool reopenMissing = false)
        {
            if (layout == null) throw new ArgumentNullException("layout");
            LayoutStore.Validate(layout);
            var live = Capture();
            var matches = Match(layout.Windows, live.Windows);
            var started = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var denied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (reopenMissing)
            {
                var seen = new HashSet<string>(live.Windows.Select(w => w.ExePath), StringComparer.OrdinalIgnoreCase);
                foreach (var window in layout.Windows)
                {
                    if (matches.ContainsKey(window) || !window.CanReopen || !seen.Add(window.ExePath)) continue;
                    if (LaunchPolicy.TryStart(window)) started.Add(window.ExePath);
                    else denied.Add(window.ExePath);
                }

                if (started.Count > 0)
                {
                    var timer = Stopwatch.StartNew();
                    do
                    {
                        Thread.Sleep(200);
                        live = Capture();
                        matches = Match(layout.Windows, live.Windows);
                    }
                    while (timer.ElapsedMilliseconds < 5000 &&
                        started.Any(path => !matches.Values.Any(w => Same(w.ExePath, path))));
                }
            }

            var report = new RestoreReport();
            var pending = new Dictionary<WindowInfo, WindowTarget>();
            foreach (var saved in layout.Windows)
            {
                WindowInfo existing;
                if (!matches.TryGetValue(saved, out existing))
                {
                    report.Missing++;
                    var reason = denied.Contains(saved.ExePath) ? "could not open" :
                        started.Contains(saved.ExePath) ? "window did not appear" :
                        reopenMissing && !saved.CanReopen ? "open this app manually" : "window not found";
                    report.Issues.Add(saved.AppName + " - " + reason);
                    continue;
                }
                var target = Remap(saved, layout.Displays, live.Displays);
                if (NativeWindows.Apply(existing, target)) pending.Add(existing, target);
                else
                {
                    report.Failed++;
                    report.Issues.Add(saved.AppName + " - window unavailable or access denied");
                }
            }

            // Asynchronous placement can be accepted by Windows but rejected
            // by the target app. Check completion before reporting success.
            var waiting = Stopwatch.StartNew();
            bool retried = false;
            if (pending.Count > 0) Thread.Sleep(80);
            while (pending.Count > 0 && waiting.ElapsedMilliseconds < 850)
            {
                foreach (var pair in pending.ToArray())
                {
                    if (!NativeWindows.AtTarget(pair.Key, pair.Value)) continue;
                    report.Restored++;
                    if (started.Contains(pair.Key.ExePath)) report.Reopened++;
                    pending.Remove(pair.Key);
                }
                // Some frameworks reapply their own cached RestoreBounds
                // after the transition out of minimized/maximized state.
                // Retry once when that transition has had time to finish.
                if (!retried && waiting.ElapsedMilliseconds >= 225)
                {
                    retried = true;
                    foreach (var pair in pending)
                        if (pair.Key.State != "Normal" && pair.Value.State == "Normal")
                            NativeWindows.Apply(pair.Key, pair.Value);
                }
                if (pending.Count > 0) Thread.Sleep(35);
            }
            foreach (var window in pending.Keys)
            {
                report.Failed++;
                report.Issues.Add(window.AppName + " - could not verify placement");
            }
            return report;
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // Make stronger assignments across the entire layout before a weak
        // same-app match can consume a better candidate for a later entry.
        internal static Dictionary<WindowInfo, WindowInfo> Match(List<WindowInfo> saved, List<WindowInfo> current)
        {
            var matched = new Dictionary<WindowInfo, WindowInfo>();
            var available = new List<WindowInfo>(current);
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (var window in saved)
                {
                    if (matched.ContainsKey(window)) continue;
                    var candidate = available.FirstOrDefault(live =>
                        !string.IsNullOrEmpty(live.ExePath) && Same(window.ExePath, live.ExePath) &&
                        IsCandidate(window, live, pass));
                    if (candidate == null) continue;
                    matched.Add(window, candidate);
                    available.Remove(candidate);
                }
            }
            return matched;
        }

        private static bool IsCandidate(WindowInfo saved, WindowInfo live, int pass)
        {
            bool sameClass = Same(saved.WindowClass, live.WindowClass);
            if (pass == 0)
                return sameClass && saved.Created != 0 && saved.Created == live.Created &&
                    saved.ProcessId == live.ProcessId && saved.Handle == live.Handle;
            bool sameTitle = !string.IsNullOrWhiteSpace(saved.Title) && Same(saved.Title, live.Title);
            if (pass == 1) return sameClass && sameTitle;
            if (pass == 2) return sameTitle;

            // Several unrelated Store apps can be hosted by the same
            // ApplicationFrameHost process. Avoid guessing across apps.
            if (saved.ExePath.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return false;
            // WPF generates a per-window GUID at the end of the class
            // name. A fresh instance won't have the original class string.
            return sameClass || (IsWpfClass(live.WindowClass) && IsWpfClass(saved.WindowClass));
        }

        private static bool IsWpfClass(string name)
        {
            return !string.IsNullOrEmpty(name) && name.StartsWith("HwndWrapper[", StringComparison.Ordinal);
        }

        private static int ScaleWithin(int value, double factor, int max)
        {
            return (int)Math.Max(0, Math.Min(max, Math.Round(value * factor)));
        }

        internal static WindowTarget Remap(WindowInfo window, List<DisplayInfo> original, List<DisplayInfo> current)
        {
            var from = original.FirstOrDefault(d => Same(d.Device, window.Device)) ??
                original.FirstOrDefault(d => d.Primary) ?? original[0];
            var to = current.FirstOrDefault(d => Same(d.Device, window.Device)) ??
                current.FirstOrDefault(d => d.Primary) ?? current[0];
            int left = window.X - from.X, top = window.Y - from.Y;
            // Snapped windows can extend an invisible resize border beyond
            // the work area. Preserve that border on unchanged displays.
            if (from.Width == to.Width && from.Height == to.Height && Same(from.Device, to.Device) &&
                left >= -16 && top >= -16 && left + window.Width <= to.Width + 16 &&
                top + window.Height <= to.Height + 16)
                return new WindowTarget
                {
                    Display = to, State = window.State, Width = window.Width, Height = window.Height,
                    X = to.X + left, Y = to.Y + top
                };

            double sx = to.Width / (double)from.Width;
            double sy = to.Height / (double)from.Height;
            int width = Math.Max(1, ScaleWithin(window.Width, sx, to.Width));
            int height = Math.Max(1, ScaleWithin(window.Height, sy, to.Height));
            return new WindowTarget
            {
                Display = to,
                State = window.State,
                Width = width,
                Height = height,
                X = to.X + ScaleWithin(left, sx, to.Width - width),
                Y = to.Y + ScaleWithin(top, sy, to.Height - height)
            };
        }
    }
}
