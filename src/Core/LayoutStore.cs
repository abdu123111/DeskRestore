using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace DeskRestore
{
    public sealed class LayoutStore
    {
        private const int MaxBytes = 8 * 1024 * 1024;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DeskRestore layout v1");
        private readonly string directory;

        public int UnreadableCount { get; private set; }

        public LayoutStore()
            : this(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "DeskRestore", "Layouts"))
        {
        }

        public LayoutStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Missing layout folder.");
            this.directory = Path.GetFullPath(directory);
        }

        public List<Layout> Load()
        {
            UnreadableCount = 0;
            var layouts = new List<Layout>();
            if (!Directory.Exists(directory)) return layouts;

            foreach (var file in Directory.EnumerateFiles(directory, "*.desk"))
            {
                try
                {
                    var item = Read(file);
                    if (!string.Equals(file, ProfilePath(item.Id), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unexpected layout ID.");
                    CheckName(item.Name);
                    Validate(item);
                    layouts.Add(item);
                }
                catch (Exception ex)
                {
                    // Keep the damaged file untouched. A single unreadable
                    // layout must not hide the rest of the library.
                    if (!(ex is IOException || ex is InvalidDataException ||
                        ex is UnauthorizedAccessException || ex is CryptographicException ||
                        ex is SerializationException || ex is ArgumentException)) throw;
                    UnreadableCount++;
                }
            }
            return layouts.OrderByDescending(x => x.SavedUtc).ToList();
        }

        public void Save(Layout layout)
        {
            if (layout == null) throw new ArgumentNullException("layout");
            Validate(layout);
            var name = CheckName(layout.Name);
            var id = string.IsNullOrEmpty(layout.Id) ? Guid.NewGuid().ToString("N") : layout.Id;
            Write(layout, id, name, DateTime.UtcNow);
        }

        public void Rename(Layout layout, string name)
        {
            if (layout == null) throw new ArgumentNullException("layout");
            Validate(layout);
            Write(layout, layout.Id, CheckName(name), layout.SavedUtc);
        }

        public void Delete(Layout layout)
        {
            if (layout == null) throw new ArgumentNullException("layout");
            if (Directory.Exists(directory)) File.Delete(ProfilePath(layout.Id));
        }

        private string ProfilePath(string id)
        {
            Guid parsed;
            if (!Guid.TryParseExact(id, "N", out parsed)) throw new ArgumentException("Invalid layout ID.");
            return Path.Combine(directory, parsed.ToString("N") + ".desk");
        }

        private static string CheckName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120 || name.Any(char.IsControl))
                throw new ArgumentException("Use a layout name between 1 and 120 characters.");
            return name.Trim();
        }

        internal static void Validate(Layout layout)
        {
            if (layout.Displays == null || layout.Displays.Count < 1 ||
                layout.Displays.Any(d => d == null || string.IsNullOrEmpty(d.Device) ||
                    !ValidBounds(d.X, d.Y, d.Width, d.Height)))
                throw new InvalidDataException("Invalid display geometry.");
            if (layout.Windows == null || layout.Windows.Count < 1 ||
                layout.Windows.Any(w => w == null || string.IsNullOrWhiteSpace(w.ExePath) ||
                    !ValidBounds(w.X, w.Y, w.Width, w.Height) ||
                    !(w.State == "Normal" || w.State == "Maximized" || w.State == "Minimized")))
                throw new InvalidDataException("Select at least one valid window.");
        }

        private static bool ValidBounds(int x, int y, int width, int height)
        {
            return x >= -1000000 && x <= 1000000 && y >= -1000000 && y <= 1000000 &&
                width > 0 && width <= 1000000 && height > 0 && height <= 1000000;
        }

        private static Layout Read(string file)
        {
            byte[] protectedData;
            using (var stream = File.OpenRead(file))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length == 0 || stream.Length > MaxBytes)
                    throw new InvalidDataException("Invalid saved layout length.");
                protectedData = reader.ReadBytes((int)stream.Length);
            }
            var data = ProtectedData.Unprotect(protectedData, Entropy, DataProtectionScope.CurrentUser);
            using (var memory = new MemoryStream(data))
            {
                var layout = (Layout)new DataContractJsonSerializer(typeof(Layout)).ReadObject(memory);
                if (layout == null) throw new InvalidDataException("Empty layout.");
                return layout;
            }
        }

        private void Write(Layout source, string id, string name, DateTime timestamp)
        {
            var path = ProfilePath(id);
            var snapshot = new Layout
            {
                Id = id, Name = name, SavedUtc = timestamp,
                Windows = source.Windows, Displays = source.Displays
            };
            byte[] protectedData;
            using (var memory = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Layout)).WriteObject(memory, snapshot);
                protectedData = ProtectedData.Protect(memory.ToArray(), Entropy, DataProtectionScope.CurrentUser);
            }
            if (protectedData.Length > MaxBytes) throw new InvalidDataException("Layout too large.");

            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(protectedData, 0, protectedData.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            source.Id = id;
            source.Name = name;
            source.SavedUtc = timestamp;
        }
    }
}
