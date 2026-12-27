using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace OneClickUnpack
{
    internal sealed class Archive
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex Part = new Regex(@"^(.*)\.part([0-9]+)\.rar$", Options);
        private static readonly Regex Numbered = new Regex(@"^(.*)\.([0-9]{3,})$", Options);
        private static readonly Regex Legacy = new Regex(@"^(.*)\.([rz])[0-9]{2,}$", Options);
        private static readonly Regex Standard = new Regex(@"\.(zip|rar|7z)$", Options);
        private static readonly Regex Disguised = new Regex(@"^\.(jpe?g|png|gif|webp|bmp|txt)$", Options);

        public static bool CanStream(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '\\', '/' }) >= 0 || Part.IsMatch(name)) return false;
            string ext = Path.GetExtension(name);
            return ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".rar", StringComparison.OrdinalIgnoreCase) || Disguised.IsMatch(ext) || ext.Length == 0;
        }

        public static bool MayContainArchive(string path, byte[] buffer, int length)
        {
            return Standard.IsMatch(path) || Legacy.IsMatch(path) || Numbered.IsMatch(path) ||
                DetectFormat(buffer, length) != null;
        }

        public readonly string Entry;
        public readonly string Name;
        public readonly string DetectedFormat;

        private Archive(string entry, string name, string detectedFormat = null)
        {
            Entry = entry;
            Name = name;
            DetectedFormat = detectedFormat;
        }

        private static Archive Identify(string file, bool explicitFile)
        {
            string dir = Path.GetDirectoryName(file);
            string name = Path.GetFileName(file);
            Match match = Part.Match(name);
            if (match.Success)
            {
                string stem = match.Groups[1].Value;
                string first = stem + ".part" + "1".PadLeft(match.Groups[2].Length, '0') + ".rar";
                // part10.rar can belong to either part01.rar or part1.rar.
                if (!File.Exists(Path.Combine(dir, first)))
                {
                    string unpadded = stem + ".part1.rar";
                    if (File.Exists(Path.Combine(dir, unpadded))) first = unpadded;
                }
                return new Archive(Path.Combine(dir, first), stem);
            }
            if (Standard.IsMatch(name))
                return new Archive(file, Path.GetFileNameWithoutExtension(file));

            match = Legacy.Match(name);
            if (match.Success)
            {
                string stem = match.Groups[1].Value;
                string ext = match.Groups[2].Value.Equals("z", StringComparison.OrdinalIgnoreCase) ? ".zip" : ".rar";
                return new Archive(Path.Combine(dir, stem + ext), stem);
            }

            match = Numbered.Match(name);
            if (!match.Success)
            {
                // Only probe likely wrappers. APK, JAR and other assets also use ZIP internally.
                string extension = Path.GetExtension(name);
                if (extension.Length > 0 && !Disguised.IsMatch(extension)) return null;
                string format = DetectFormat(file);
                return format == null ? null : new Archive(file, Path.GetFileNameWithoutExtension(name), format);
            }
            string baseName = match.Groups[1].Value;
            int width = match.Groups[2].Length;
            string start = Path.Combine(dir, baseName + "." + "1".PadLeft(width, '0'));
            if (width > 3 && !File.Exists(start) && File.Exists(Path.Combine(dir, baseName + ".001")))
                start = Path.Combine(dir, baseName + ".001");
            if (Standard.IsMatch(baseName)) return new Archive(start, Path.GetFileNameWithoutExtension(baseName));

            // Games may contain unrelated assets with numeric extensions.
            if (!explicitFile && (!file.Equals(start, StringComparison.OrdinalIgnoreCase) || DetectFormat(file) == null))
                return null;
            return new Archive(start, baseName);
        }

        private static string DetectFormat(string file)
        {
            var bytes = new byte[8];
            int length;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bytes.Length))
                    length = stream.Read(bytes, 0, bytes.Length);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            return DetectFormat(bytes, length);
        }

        private static string DetectFormat(byte[] bytes, int length)
        {
            uint header = BitConverter.ToUInt32(bytes, 0);
            if (length >= 4 && (header == 0x04034B50 || header == 0x06054B50)) return "ZIP";
            if (length >= 6 && header == 0xAFBC7A37 && bytes[4] == 0x27 && bytes[5] == 0x1C) return "7Z";
            if (length >= 7 && header == 0x21726152 && bytes[4] == 0x1A && bytes[5] == 0x07 &&
                (bytes[6] == 0 || (length == 8 && bytes[6] == 1 && bytes[7] == 0))) return "RAR";
            return null;
        }

        public static List<Archive> Find(IEnumerable<string> inputs, bool recursive, CancellationToken token)
        {
            var found = new List<Archive>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, bool> add = (file, selected) =>
            {
                var archive = Identify(file, selected);
                if (archive != null && seen.Add(archive.Entry)) found.Add(archive);
            };

            foreach (string input in inputs)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.GetFullPath(input);
                if (!Directory.Exists(path))
                {
                    add(path, true);
                    continue;
                }

                var dirs = new Stack<string>();
                dirs.Push(path);
                while (dirs.Count > 0)
                {
                    foreach (var item in new DirectoryInfo(dirs.Pop()).EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if ((item.Attributes & FileAttributes.Directory) == 0) add(item.FullName, false);
                        else if (recursive) dirs.Push(item.FullName);
                    }
                }
            }
            return found;
        }
    }
}
