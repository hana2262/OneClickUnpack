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

        public readonly string Entry;
        public readonly string Name;

        private Archive(string entry, string name)
        {
            Entry = entry;
            Name = name;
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
            if (!match.Success) return null;
            string baseName = match.Groups[1].Value;
            int width = match.Groups[2].Length;
            string start = Path.Combine(dir, baseName + "." + "1".PadLeft(width, '0'));
            if (width > 3 && !File.Exists(start) && File.Exists(Path.Combine(dir, baseName + ".001")))
                start = Path.Combine(dir, baseName + ".001");
            if (Standard.IsMatch(baseName)) return new Archive(start, Path.GetFileNameWithoutExtension(baseName));

            // Games may contain unrelated assets with numeric extensions.
            if (!explicitFile && (!file.Equals(start, StringComparison.OrdinalIgnoreCase) || !HasArchiveHeader(file)))
                return null;
            return new Archive(start, baseName);
        }

        private static bool HasArchiveHeader(string file)
        {
            var bytes = new byte[4];
            using (var stream = File.OpenRead(file))
            {
                if (stream.Read(bytes, 0, 4) < 4) return false;
            }
            uint header = BitConverter.ToUInt32(bytes, 0);
            return header == 0xAFBC7A37 || header == 0x04034B50 || header == 0x21726152;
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
