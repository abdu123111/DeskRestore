using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DeskRestore
{
    // A snapshot contains window metadata only. No document data, command
    // lines, desktop screenshots, or browser sessions are collected.
    [DataContract]
    public sealed class Layout
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public DateTime SavedUtc { get; set; }
        [DataMember] public List<DisplayInfo> Displays { get; set; }
        [DataMember] public List<WindowInfo> Windows { get; set; }

        public Layout()
        {
            Displays = new List<DisplayInfo>();
            Windows = new List<WindowInfo>();
        }
    }

    [DataContract]
    public sealed class DisplayInfo
    {
        [DataMember] public string Device { get; set; }
        [DataMember] public bool Primary { get; set; }
        [DataMember] public int X { get; set; }
        [DataMember] public int Y { get; set; }
        [DataMember] public int Width { get; set; }
        [DataMember] public int Height { get; set; }

        // WINDOWPLACEMENT uses workspace coordinates. The UI and saved
        // positions always use virtual-screen coordinates instead.
        internal int OffsetX { get; set; }
        internal int OffsetY { get; set; }
        internal IntPtr Monitor { get; set; }
    }

    [DataContract]
    public sealed class WindowInfo
    {
        [DataMember] public string Title { get; set; }
        [DataMember] public string AppName { get; set; }
        [DataMember] public string ExePath { get; set; }
        [DataMember] public string Device { get; set; }
        [DataMember] public string State { get; set; }
        [DataMember] public int X { get; set; }
        [DataMember] public int Y { get; set; }
        [DataMember] public int Width { get; set; }
        [DataMember] public int Height { get; set; }

        // A handle is only a hint. Windows reuses both handles and PIDs.
        [DataMember] internal long Handle { get; set; }
        [DataMember] internal int ProcessId { get; set; }
        [DataMember] internal long Created { get; set; }
        [DataMember] internal string WindowClass { get; set; }
        [DataMember] internal string CapturedLaunchPath { get; set; }

        public bool CanReopen
        {
            get
            {
                return !string.IsNullOrEmpty(CapturedLaunchPath)
                    && string.Equals(CapturedLaunchPath, ExePath, StringComparison.OrdinalIgnoreCase)
                    && LaunchPolicy.IsSupported(ExePath);
            }
        }
    }

    public sealed class RestoreReport
    {
        // Restored includes successful placements of newly opened windows.
        public int Restored { get; internal set; }
        public int Reopened { get; internal set; }
        public int Missing { get; internal set; }
        public int Failed { get; internal set; }
        public List<string> Issues { get; private set; }

        public RestoreReport()
        {
            Issues = new List<string>();
        }
    }
}
