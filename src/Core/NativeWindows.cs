using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DeskRestore
{
    internal static class NativeWindows
    {
        private const uint NearestMonitor = 2;
        private const int DwmwaCloaked = 14;
        private const int GwlExStyle = -20;
        private const int ToolWindow = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000;
        private const int SwMinimized = 2, SwMaximized = 3;
        private const int WpfAsync = 4, SwShowNoActivate = 4, SwShowMinNoActive = 7;
        private const uint QueryLimited = 0x1000;

        private static readonly HashSet<string> IgnoredClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "Windows.UI.Core.CoreWindow", "Windows.UI.Composition.DesktopWindowContentBridge",
            "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TaskListThumbnailWnd",
            "NotifyIconOverflowWindow", "DV2ControlHost", "ApplicationManager_DesktopShellWindow",
            "#32768", "tooltips_class32", "SysShadow"
        };

        private static readonly HashSet<string> IgnoredProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SearchHost", "SearchApp", "StartMenuExperienceHost", "ShellExperienceHost",
            "TextInputHost", "ShellHost", "LockApp", "LogonUI", "Widgets", "WidgetService",
            "ScreenClippingHost", "GameBar", "GameBarFTServer", "SystemSettingsBroker",
            "MicrosoftWindows.Client.CBS", "dwm", "sihost", "ctfmon"
        };

        private static readonly Dictionary<string, string> FriendlyNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "explorer", "File Explorer" }, { "chrome", "Google Chrome" },
            { "msedge", "Microsoft Edge" }, { "firefox", "Firefox" }, { "brave", "Brave" },
            { "Code", "Visual Studio Code" }, { "devenv", "Visual Studio" },
            { "ApplicationFrameHost", "Windows app" }, { "SystemSettings", "Settings" },
            { "notepad", "Notepad" }, { "notepad++", "Notepad++" }, { "mspaint", "Paint" },
            { "WindowsTerminal", "Terminal" }, { "winword", "Word" }, { "excel", "Excel" },
            { "powerpnt", "PowerPoint" }, { "outlook", "Outlook" }, { "vlc", "VLC" }
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { internal int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { internal int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Placement
        {
            internal int Length, Flags, Show;
            internal Point Min, Max;
            internal Rect Normal;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            internal int Size;
            internal Rect Monitor, Work;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            internal string Device;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr state);
        private delegate bool WindowCallback(IntPtr hwnd, IntPtr state);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr state);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder value, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder value, int count);
        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int processId);
        [DllImport("user32.dll")]
        private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int data, int bytes);
        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int length);
        [DllImport("kernel32.dll")]
        private static extern bool GetProcessTimes(IntPtr process, out long created, out long exited,
            out long kernel, out long user);

        internal static List<DisplayInfo> Displays()
        {
            var displays = new List<DisplayInfo>();
            MonitorCallback callback = delegate(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr state)
            {
                MonitorInfo m = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref m) && m.Work.Right > m.Work.Left && m.Work.Bottom > m.Work.Top)
                {
                    displays.Add(new DisplayInfo
                    {
                        Monitor = monitor, Device = m.Device, Primary = (m.Flags & 1) != 0,
                        X = m.Work.Left, Y = m.Work.Top,
                        Width = m.Work.Right - m.Work.Left, Height = m.Work.Bottom - m.Work.Top,
                        OffsetX = m.Work.Left - m.Monitor.Left, OffsetY = m.Work.Top - m.Monitor.Top
                    });
                }
                return true;
            };
            if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (displays.Count == 0) throw new InvalidOperationException("No active displays are available.");
            return displays.OrderByDescending(d => d.Primary).ThenBy(d => d.X).ThenBy(d => d.Y).ToList();
        }

        internal static List<WindowInfo> Enumerate(List<DisplayInfo> displays)
        {
            int self;
            using (Process process = Process.GetCurrentProcess()) self = process.Id;
            var windows = new List<WindowInfo>();
            WindowCallback callback = delegate(IntPtr hwnd, IntPtr state)
            {
                WindowInfo window = Inspect(hwnd, self, displays);
                if (window != null) windows.Add(window);
                return true;
            };
            if (!EnumWindows(callback, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return windows;
        }

        private static WindowInfo Inspect(IntPtr hwnd, int self, List<DisplayInfo> displays)
        {
            int pid, cloaked;
            if (!IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == self) return null;
            int styles = GetWindowLong(hwnd, GwlExStyle);
            if ((styles & (ToolWindow | NoActivate)) != 0 ||
                ((styles & AppWindow) == 0 && GetWindow(hwnd, 4 /* GW_OWNER */) != IntPtr.Zero)) return null;
            if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out cloaked, sizeof(int)) == 0 && cloaked != 0) return null;

            var buffer = new StringBuilder(1024);
            if (GetClassName(hwnd, buffer, buffer.Capacity) == 0) return null;
            var className = buffer.ToString();
            if (IgnoredClasses.Contains(className)) return null;
            buffer.Clear();
            if (GetWindowText(hwnd, buffer, buffer.Capacity) == 0) return null;
            var title = buffer.ToString().Trim();
            if (title.Length == 0) return null;

            string path;
            long created;
            if (!ProcessIdentity(pid, out path, out created)) return null;
            var exe = Path.GetFileNameWithoutExtension(path);
            if (IgnoredProcesses.Contains(exe)) return null;
            if (string.Equals(exe, "explorer", StringComparison.OrdinalIgnoreCase)
                && className != "CabinetWClass" && className != "ExploreWClass") return null;
            string app;
            if (!FriendlyNames.TryGetValue(exe, out app)) app = exe;

            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(hwnd, ref placement)) return null;
            var rectangle = placement.Normal;
            int width = rectangle.Right - rectangle.Left, height = rectangle.Bottom - rectangle.Top;
            if (width <= 0 || height <= 0) return null;
            var monitor = MonitorFromWindow(hwnd, NearestMonitor);
            var display = displays.FirstOrDefault(d => d.Monitor == monitor) ?? displays[0];
            return new WindowInfo
            {
                Title = title, AppName = app, ExePath = path, WindowClass = className,
                Handle = hwnd.ToInt64(), ProcessId = pid, Created = created, Device = display.Device,
                X = rectangle.Left + display.OffsetX, Y = rectangle.Top + display.OffsetY,
                Width = width, Height = height,
                State = placement.Show == SwMaximized ? "Maximized" :
                    placement.Show == SwMinimized ? "Minimized" : "Normal",
                CapturedLaunchPath = LaunchPolicy.IsSupported(path) ? path : null
            };
        }

        private static bool ProcessIdentity(int pid, out string path, out long created)
        {
            path = null;
            created = 0;
            var process = OpenProcess(QueryLimited, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                long exited, kernel, user;
                if (!GetProcessTimes(process, out created, out exited, out kernel, out user)) return false;
                int length = 32768;
                var buffer = new StringBuilder(length);
                if (!QueryFullProcessImageName(process, 0, buffer, ref length)) return false;
                path = buffer.ToString();
                return path.Length > 0;
            }
            finally { CloseHandle(process); }
        }

        private static bool StillSameWindow(WindowInfo live)
        {
            var hwnd = new IntPtr(live.Handle);
            int pid, cloaked;
            long created;
            string path;
            return IsWindowVisible(hwnd) && GetWindowThreadProcessId(hwnd, out pid) != 0 &&
                pid == live.ProcessId && !IsHungAppWindow(hwnd) &&
                (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out cloaked, sizeof(int)) != 0 || cloaked == 0) &&
                ProcessIdentity(pid, out path, out created) && created == live.Created &&
                string.Equals(path, live.ExePath, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Apply(WindowInfo live, WindowTarget target)
        {
            if (!StillSameWindow(live)) return false;
            var hwnd = new IntPtr(live.Handle);
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(hwnd, ref placement)) return false;
            int x = target.X - target.Display.OffsetX, y = target.Y - target.Display.OffsetY;
            placement.Normal = new Rect { Left = x, Top = y, Right = x + target.Width, Bottom = y + target.Height };
            placement.Flags = WpfAsync;
            placement.Max = new Point { X = -1, Y = -1 };

            // Maximizing an already-maximized window on a different monitor
            // can leave it pinned to the old display unless first restored.
            if (target.State == "Maximized" && live.Device != target.Display.Device)
            {
                placement.Show = SwShowNoActivate;
                if (!SetWindowPlacement(hwnd, ref placement)) return false;
            }
            placement.Show = target.State == "Maximized" ? SwMaximized :
                target.State == "Minimized" ? SwShowMinNoActive : SwShowNoActivate;
            return SetWindowPlacement(hwnd, ref placement);
        }

        internal static bool AtTarget(WindowInfo live, WindowTarget target)
        {
            var hwnd = new IntPtr(live.Handle);
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            int pid;
            if (GetWindowThreadProcessId(hwnd, out pid) == 0 || pid != live.ProcessId ||
                !GetWindowPlacement(hwnd, ref placement)) return false;
            if (target.State == "Maximized")
                return placement.Show == SwMaximized && MonitorFromWindow(hwnd, NearestMonitor) == target.Display.Monitor;
            if ((target.State == "Minimized") != (placement.Show == SwMinimized) ||
                placement.Show == SwMaximized) return false;
            var rect = placement.Normal;
            // Small border differences are normal across DPI contexts.
            return Math.Abs(rect.Left + target.Display.OffsetX - target.X) <= 16 &&
                Math.Abs(rect.Top + target.Display.OffsetY - target.Y) <= 16 &&
                Math.Abs(rect.Right - rect.Left - target.Width) <= 16 &&
                Math.Abs(rect.Bottom - rect.Top - target.Height) <= 16;
        }
    }
}
