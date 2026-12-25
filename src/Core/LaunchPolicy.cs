using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace DeskRestore
{
    // Only reviewed, argument-free GUI entry points are launchable. Paths
    // captured outside this set are still useful for matching open windows.
    internal static class LaunchPolicy
    {
        private static readonly string[] Applications =
        {
            @"Google\Chrome\Application\chrome.exe",
            @"Microsoft\Edge\Application\msedge.exe",
            @"BraveSoftware\Brave-Browser\Application\brave.exe",
            @"Mozilla Firefox\firefox.exe",
            @"Microsoft VS Code\Code.exe",
            @"Notepad++\notepad++.exe",
            @"Sublime Text\sublime_text.exe",
            @"VideoLAN\VLC\vlc.exe",
            @"7-Zip\7zFM.exe",
            @"LibreOffice\program\soffice.exe",
            @"Microsoft Office\root\Office16\WINWORD.EXE",
            @"Microsoft Office\root\Office16\EXCEL.EXE",
            @"Microsoft Office\root\Office16\POWERPNT.EXE",
            @"Microsoft Office\root\Office16\OUTLOOK.EXE",
            @"Steam\steam.exe"
        };

        private static readonly string SystemDirectory = Environment.SystemDirectory;
        private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        private static readonly HashSet<string> Approved = BuildList();

        private static HashSet<string> BuildList()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in new[] { ProgramFiles, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                if (string.IsNullOrWhiteSpace(folder)) continue;
                foreach (var relative in Applications) result.Add(Path.Combine(folder, relative));
            }
            foreach (string file in new[] { "notepad.exe", "mspaint.exe", "calc.exe" })
                result.Add(Path.Combine(SystemDirectory, file));
            return result;
        }

        private static string Resolve(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Approved.Contains(path)) return path;

            // Windows 11 Notepad may run from a versioned package that cannot
            // be started directly. Always launch the known system entry point.
            if (path.StartsWith(Path.Combine(ProgramFiles, @"WindowsApps\Microsoft.WindowsNotepad_"),
                StringComparison.OrdinalIgnoreCase) &&
                path.EndsWith(@"__8wekyb3d8bbwe\Notepad\Notepad.exe", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(SystemDirectory, "notepad.exe");
            return null;
        }

        internal static bool IsSupported(string path)
        {
            return Resolve(path) != null;
        }

        internal static bool TryStart(WindowInfo window)
        {
            if (!window.CanReopen) return false;
            string path = Resolve(window.ExePath);
            try
            {
                if (path == null || !Path.IsPathRooted(path) || path.StartsWith(@"\\") ||
                    new DriveInfo(Path.GetPathRoot(path)).DriveType != DriveType.Fixed ||
                    !File.Exists(path)) return false;
                // Do not follow application directories replaced by links.
                for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                }
                var start = new ProcessStartInfo(path)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(path)
                };
                using (var process = Process.Start(start)) return process != null;
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException ||
                    ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception ||
                    ex is System.Security.SecurityException) return false;
                throw;
            }
        }
    }
}
