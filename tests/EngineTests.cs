using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DeskRestore
{
    internal static class EngineTests
    {
        private static int passed;

        private static void Check(bool result, string name)
        {
            if (!result) throw new Exception("Failed: " + name);
            Console.WriteLine("PASS  " + name);
            passed++;
        }

        private static DisplayInfo Display(string name, int x, int y, int width, int height, bool primary)
        {
            return new DisplayInfo { Device = name, X = x, Y = y, Width = width, Height = height, Primary = primary };
        }

        private static WindowInfo Example(string title)
        {
            return new WindowInfo
            {
                AppName = "Example", Title = title, ExePath = @"C:\Example\Example.exe",
                Device = "Left", State = "Normal", X = -1800, Y = 100, Width = 800, Height = 500,
                WindowClass = "ExampleFrame"
            };
        }

        private static void Geometry()
        {
            var left = Display("Left", -2000, -100, 2000, 1000, false);
            var right = Display("Right", 0, 40, 1000, 500, true);
            var old = new List<DisplayInfo> { left, right };
            var window = Example("A");
            var actual = Desktop.Remap(window, old, old);
            Check(actual.X == window.X && actual.Y == window.Y && actual.Width == 800 && actual.Height == 500,
                "Negative-coordinate monitor preserves geometry");
            actual = Desktop.Remap(window, old, new List<DisplayInfo> { right });
            Check(actual.Display == right && actual.X == 100 && actual.Y == 140 &&
                actual.Width == 400 && actual.Height == 250, "Unplugged display scales to primary work area");
            var moved = Display("Left", 1000, 20, 1000, 1500, false);
            actual = Desktop.Remap(window, old, new List<DisplayInfo> { right, moved });
            Check(actual.Display == moved && actual.X == 1100 && actual.Y == 320 &&
                actual.Width == 400 && actual.Height == 750, "Monitor rotation and origin change");
            window.Width = 3000;
            window.X = 200;
            window.Y = -2000;
            window.State = "Maximized";
            actual = Desktop.Remap(window, old, old);
            Check(actual.X == left.X && actual.Y == left.Y && actual.Width == left.Width &&
                actual.State == "Maximized", "Oversized and offscreen windows are clamped");
            window.State = "Minimized";
            window.X = -300;
            window.Y = 800;
            window.Width = 450;
            actual = Desktop.Remap(window, old, old);
            Check(actual.X == -450 && actual.Y == 400 && actual.State == "Minimized", "Right and bottom bounds");
            window.X = left.X - 8;
            window.Y = left.Y;
            window.Width = 1016;
            window.Height = 1008;
            actual = Desktop.Remap(window, old, old);
            Check(actual.X == window.X && actual.Height == window.Height, "Preserve resize borders on a snapped window");
        }

        private static void Matching()
        {
            var a = Example("A");
            var b = Example("B");
            var saved = new List<WindowInfo> { a, b };
            var currentB = Example("B");
            var changed = Example("C");
            var current = new List<WindowInfo> { currentB, changed };
            var result = Desktop.Match(saved, current);
            Check(result.Count == 2 && result[b] == currentB && result[a] == changed,
                "Title match gets priority over same-app fallback");
            current.Remove(changed);
            result = Desktop.Match(saved, current);
            Check(result.Count == 1 && result[b] == currentB, "Never reuse a live window");
            a.Created = currentB.Created = 123;
            a.ProcessId = currentB.ProcessId = 100;
            a.Handle = currentB.Handle = 42;
            Check(Desktop.Match(saved, current)[a] == currentB, "Same live handle wins after a title change");
            currentB.Created++;
            Check(Desktop.Match(saved, current)[b] == currentB, "Recycled PID and handle excluded from identity pass");
            currentB.ExePath = @"C:\Other\Example.exe";
            Check(Desktop.Match(saved, current).Count == 0, "An executable name alone is insufficient");
            a.ExePath = currentB.ExePath = @"C:\Windows\System32\ApplicationFrameHost.exe";
            Check(Desktop.Match(saved, current).Count == 0, "No guesses across unrelated hosted apps");
            a.ExePath = currentB.ExePath = @"C:\ExampleWpf\Example.exe";
            a.WindowClass = "HwndWrapper[Example.exe;old]";
            currentB.WindowClass = "HwndWrapper[Example.exe;new]";
            Check(Desktop.Match(saved, current)[a] == currentB, "Handle WPF class name changes after restart");
        }

        private static void LaunchChecks()
        {
            var window = Example("Test");
            var path = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            window.ExePath = path;
            Check(!window.CanReopen, "Manual path alone does not authorize launching");
            window.CapturedLaunchPath = path;
            Check(window.CanReopen, "Supported local GUI path recognized");
            window.ExePath = Path.Combine(Environment.SystemDirectory, "mspaint.exe");
            Check(!window.CanReopen, "Retargeted executable rejected");
            var blocked = new[]
            {
                @"\\server\share\notepad.exe", @"C:\Users\Public\chrome.exe",
                Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                path + " document.txt", @"C:\Program Files\other\launch.bat"
            };
            Check(blocked.All(x => !LaunchPolicy.IsSupported(x)), "Shells, arguments, scripts and untrusted paths blocked");
        }

        private static void Storage()
        {
            string temp = Path.Combine(Path.GetTempPath(), "DeskRestore-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LayoutStore(temp);
                Check(store.Load().Count == 0 && !Directory.Exists(temp), "Empty store has no side effects");
                var layout = new Layout { Name = "  مكتب / Focus  " };
                layout.Displays.Add(Display("Left", -2000, -100, 2000, 1000, true));
                layout.Windows.Add(Example("Private title 843532 over here"));
                store.Save(layout);
                var saved = store.Load().Single();
                Check(saved.Name == "مكتب / Focus" && saved.Id == layout.Id && saved.SavedUtc.Kind == DateTimeKind.Utc &&
                    saved.Windows.Single().Title == layout.Windows.Single().Title && saved.Displays.Single().X == -2000,
                    "Bilingual name and geometry round trip");
                var file = Directory.GetFiles(temp, "*.desk").Single();
                var bytes = File.ReadAllBytes(file);
                Check(!Encoding.UTF8.GetString(bytes).Contains("Private title") &&
                    !Encoding.Unicode.GetString(bytes).Contains("Private title"), "Window titles are not saved in plain text");
                var stamp = saved.SavedUtc;
                store.Rename(saved, "Second");
                var renamed = store.Load().Single();
                Check(renamed.Name == "Second" && renamed.Id == saved.Id && renamed.SavedUtc == stamp,
                    "Rename keeps capture timestamp and identity");
                bool badName = false;
                try { store.Rename(renamed, "   "); } catch (ArgumentException) { badName = true; }
                Check(badName && store.Load().Single().Name == "Second", "Invalid rename leaves existing file untouched");
                renamed.Id = @"..\outside";
                bool badId = false;
                try { store.Delete(renamed); } catch (ArgumentException) { badId = true; }
                Check(badId, "Invalid profile ID rejected");
                File.WriteAllText(Path.Combine(temp, "broken.desk"), "invalid");
                Check(store.Load().Count == 1 && store.UnreadableCount == 1, "Unreadable profile does not hide healthy profiles");
                store.Delete(saved);
                Check(store.Load().Count == 0 && !File.Exists(file), "Delete only removes the selected file");
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
        }

        // Optional interactive test. Only windows created by this test process
        // family are ever submitted for placement. No app launch is requested
        // through the restore engine.
        private sealed class FixtureForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private static void Fixture(string id)
        {
            using (var form = new FixtureForm
            {
                Text = id, StartPosition = FormStartPosition.Manual, Size = new Size(320, 220),
                Location = new Point(60, 60), ShowInTaskbar = true, Opacity = 0.02
            })
            using (var tool = new FixtureForm
            {
                Text = id + " tool", FormBorderStyle = FormBorderStyle.FixedToolWindow,
                Opacity = 0.02, ShowInTaskbar = false
            })
            using (var timeout = new System.Windows.Forms.Timer { Interval = 15000 })
            {
                timeout.Tick += delegate { form.Close(); };
                timeout.Start();
                tool.Show();
                Application.Run(form);
            }
        }

        private static void Integration()
        {
            var id = "DeskRestore fixture " + Guid.NewGuid().ToString("N");
            var start = new ProcessStartInfo(Application.ExecutablePath, "--fixture \"" + id + "\"")
            {
                CreateNoWindow = true, UseShellExecute = false
            };
            using (var process = Process.Start(start))
            {
                try
                {
                    var timer = Stopwatch.StartNew();
                    Layout capture;
                    do
                    {
                        Thread.Sleep(100);
                        capture = Desktop.Capture();
                        capture.Windows.RemoveAll(w => w.ProcessId != process.Id);
                    }
                    while (capture.Windows.Count == 0 && timer.ElapsedMilliseconds < 4000);
                    Check(capture.Windows.Count == 1 && capture.Windows[0].Title == id,
                        "Capture the disposable fixture and exclude its tool window");
                    var window = capture.Windows.Single();
                    window.X += 50;
                    window.Y += 50;
                    window.Width += 75;
                    window.Height += 75;
                    foreach (var state in new[] { "Normal", "Minimized", "Maximized", "Normal" })
                    {
                        window.X += 20;
                        window.State = state;
                        var report = Desktop.Restore(capture);
                        Check(report.Restored == 1 && report.Missing == 0 && report.Failed == 0 &&
                            report.Reopened == 0, "Verify " + state + " fixture placement");
                    }
                    window.ExePath = @"C:\DeskRestore-Dummy\" + Guid.NewGuid().ToString("N") + ".exe";
                    var missing = Desktop.Restore(capture, true);
                    Check(missing.Missing == 1 && missing.Restored == 0 && missing.Failed == 0 &&
                        missing.Reopened == 0 && missing.Issues.Count == 1, "Missing unapproved app reported without launch");
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.CloseMainWindow();
                        if (!process.WaitForExit(1000)) process.Kill();
                    }
                }
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 2 && args[0] == "--fixture")
                {
                    Fixture(args[1]);
                    return 0;
                }
                Geometry();
                Matching();
                LaunchChecks();
                Storage();
                if (args.Contains("--integration")) Integration();
                Console.WriteLine("{0} checks passed.", passed);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
