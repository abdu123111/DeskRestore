using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskRestore
{
    internal static class AppIcons
    {
        private static readonly Dictionary<string, ImageSource> Cache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint QueryDosDevice(string name, StringBuilder target, int capacity);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string path, int index, out IntPtr large, IntPtr small, uint count);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        internal static ImageSource Get(WindowInfo info)
        {
            string path = info == null ? null : info.ExePath;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return null;

            lock (Cache)
            {
                ImageSource source;
                if (Cache.TryGetValue(path, out source)) return source;
                try { source = ReadIcon(path); }
                catch (Exception)
                {
                    // An uninstalled, inaccessible or malformed app gets the
                    // same fallback as an executable without an icon.
                    source = null;
                }
                if (Cache.Count >= 256) Cache.Clear();
                Cache[path] = source;
                return source;
            }
        }

        private static bool IsLocalFile(string path)
        {
            // Check the volume mapping before touching the filesystem.
            // Reject UNC, device paths, mapped drives and alternate streams.
            if (path.Length < 7 || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || path.IndexOf('/') >= 0) return false;
            var volume = new StringBuilder(512);
            if (QueryDosDevice(path.Substring(0, 2), volume, volume.Capacity) == 0 ||
                !volume.ToString().StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase))
                return false;

            // Check each ancestor before descending through it. Never follow
            // a junction/symlink or hydrate a cloud placeholder for an icon.
            const FileAttributes recall = (FileAttributes)(0x40000 | 0x400000);
            string current = path.Substring(0, 3);
            FileAttributes attributes = 0;
            foreach (var part in path.Substring(3).Split('\\'))
            {
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
                current = Path.Combine(current, part);
                attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.Offline | FileAttributes.ReparsePoint | recall)) != 0)
                    return false;
            }
            return (attributes & FileAttributes.Directory) == 0;
        }

        private static ImageSource ReadIcon(string path)
        {
            if (!IsLocalFile(path)) return null;
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                // Only accept executable PE images, including when a saved
                // application has been replaced with a different type of file.
                if (reader.BaseStream.Length < 64 || reader.ReadUInt16() != 0x5A4D) return null;
                reader.BaseStream.Position = 0x3C;
                int header = reader.ReadInt32();
                if (header < 64 || header > reader.BaseStream.Length - 24) return null;
                reader.BaseStream.Position = header;
                if (reader.ReadUInt32() != 0x00004550) return null;
                reader.BaseStream.Position = header + 22L;
                if ((reader.ReadUInt16() & 0x2002) != 0x0002) return null;

                // Read the file's own icon resource, bypassing document file
                // associations, shell extension handlers and process startup.
                IntPtr icon = IntPtr.Zero;
                try
                {
                    if (ExtractIconEx(path, 0, out icon, IntPtr.Zero, 1) != 1 || icon == IntPtr.Zero)
                        return null;
                    var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally
                {
                    if (icon != IntPtr.Zero) DestroyIcon(icon);
                }
            }
        }
    }
}
