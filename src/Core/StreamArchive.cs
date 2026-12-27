using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace OneClickUnpack
{
    // The outer 7-Zip process still owns volume handling and CRC checks. Each
    // inner reader pulls data from its parent, never from a temporary archive.
    internal sealed class StreamArchive
    {
        private const int Block = 256 * 1024;
        private readonly CancellationToken token;
        private readonly string root;
        private readonly byte[] zone;
        private long remaining;
        public long SkippedBytes { get; private set; }
        public int Layers { get; private set; }
        public bool NeedsScan { get; private set; }

        public static bool Available
        {
            get
            {
                try { return Environment.Is64BitProcess && Native.archive_version_number() >= 3008009; }
                catch (DllNotFoundException) { return false; }
                catch (BadImageFormatException) { return false; }
                catch (EntryPointNotFoundException) { return false; }
            }
        }

        public StreamArchive(string entry, string stage, long size, CancellationToken token)
        {
            this.token = token;
            root = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
            // Bound expansion before writing. Larger or unknown sizes use normal per-layer checks.
            remaining = Math.Min(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace - 128L * 1024 * 1024,
                Math.Max(32L * 1024 * 1024, size * 2));
            zone = Zone.Read(entry);
        }

        public void Extract(Stream source, long size, int maxLayers, Action<long> report)
        {
            long done = 0;
            var clock = Stopwatch.StartNew();
            int Read(byte[] buffer)
            {
                token.ThrowIfCancellationRequested();
                int n = 0;
                while (n < buffer.Length)
                {
                    int chunk = source.Read(buffer, n, buffer.Length - n);
                    if (chunk == 0) break;
                    n += chunk;
                }
                done += n;
                if (done > size) throw new InvalidDataException();
                if (clock.ElapsedMilliseconds >= 250)
                {
                    report(done);
                    clock.Restart();
                }
                return n;
            }
            Unpack(Read, size, maxLayers);
            if (done != size) throw new InvalidDataException();
        }

        private void Unpack(Func<byte[], int> read, long length, int levelsLeft)
        {
            if (levelsLeft <= 0) throw new InvalidDataException();
            Layers++;
            SkippedBytes += length;
            using (var archive = new Reader(read, length))
            {
                int count = 0;
                long outputBytes = 0;
                bool nested = false;
                var buffer = new byte[Block];
                while (archive.Next(out var item))
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > 500000 || nested || Native.archive_entry_is_encrypted(item) != 0 ||
                        Native.archive_entry_hardlink_w(item) != IntPtr.Zero || Native.archive_entry_symlink_w(item) != IntPtr.Zero)
                        throw new InvalidDataException();

                    string name = Marshal.PtrToStringUni(Native.archive_entry_pathname_w(item));
                    string path = SafePath(name);
                    archive.Record(name);
                    int kind = Native.archive_entry_filetype(item);
                    if (kind == 0x4000) { Directory.CreateDirectory(path); continue; }
                    long size = Native.archive_entry_size(item);
                    if (kind != 0x8000 || Native.archive_entry_size_is_set(item) == 0 || size < 0 || size > remaining)
                        throw new InvalidDataException();

                    int first = archive.Read(buffer);
                    if (count == 1 && size >= length - 65536 && size >= 64 && Archive.CanStream(name) &&
                        (IsZip(buffer, first) || IsRar5(buffer, first)))
                    {
                        int ReadNext(byte[] next)
                        {
                            if (first == 0) return archive.Read(next);
                            int n = first;
                            Buffer.BlockCopy(buffer, 0, next, 0, n);
                            first = 0;
                            return n;
                        }
                        Unpack(ReadNext, size, levelsLeft - 1);
                        nested = true;
                        continue;
                    }

                    // Check signatures while the data is in memory so ordinary images need no second read.
                    NeedsScan |= first < Math.Min(8, size) || Archive.MayContainArchive(name, buffer, first);
                    remaining -= size;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    long written = 0;
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, Block))
                    {
                        for (int n = first; n != 0; n = archive.Read(buffer))
                        {
                            token.ThrowIfCancellationRequested();
                            if (n > size - written) throw new InvalidDataException();
                            output.Write(buffer, 0, n);
                            written += n;
                        }
                    }
                    if (written != size) throw new InvalidDataException();
                    outputBytes += size;
                    long seconds = Native.archive_entry_mtime(item);
                    if (seconds > 0 && seconds <= 253402300799)
                        File.SetLastWriteTimeUtc(path, DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime);
                    if (zone != null) Zone.Write(path, zone);
                }
                if (count == 0 || (!nested && outputBytes == 0)) throw new InvalidDataException();
                archive.Finish(count);
            }
        }

        private static bool IsZip(byte[] block, int length) => length >= 4 && BitConverter.ToUInt32(block, 0) == 0x04034B50;
        private static bool IsRar5(byte[] block, int length) => length >= 8 && BitConverter.ToUInt64(block, 0) == 0x0001071A21726152;

        private string SafePath(string name)
        {
            if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) throw new InvalidDataException();
            string relative = name.Replace('/', '\\').TrimEnd('\\');
            foreach (var part in relative.Split('\\'))
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || SevenZip.ReservedName(part))
                    throw new InvalidDataException();
            string full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            return full;
        }

        private sealed class Reader : IDisposable
        {
            private readonly byte[] block = new byte[Block];
            private readonly Func<byte[], int> source;
            private readonly long length;
            private long consumed;
            private readonly Native.ReadCallback callback;
            private GCHandle pin;
            private IntPtr handle;
            private Exception failure;
            private byte[] tail;
            private readonly List<string> names = new List<string>();

            public Reader(Func<byte[], int> source, long length)
            {
                this.source = source;
                this.length = length;
                callback = Pull;
                pin = GCHandle.Alloc(block, GCHandleType.Pinned);
                try
                {
                    handle = Native.archive_read_new();
                    if (handle == IntPtr.Zero) throw new InvalidDataException();
                    Check(Native.archive_read_support_format_zip_streamable(handle));
                    Check(Native.archive_read_support_format_rar5(handle));
                    Check(Native.archive_read_open(handle, IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero));
                }
                catch { Dispose(); throw; }
            }

            private long Pull(IntPtr archive, IntPtr context, out IntPtr data)
            {
                data = pin.AddrOfPinnedObject();
                // An exception must never cross the native callback boundary.
                try { return Fill(); }
                catch (Exception ex) { failure = ex; return -1; }
            }

            private int Fill()
            {
                int n = source(block);
                if (n == 0) return 0;
                if (consumed == 0)
                {
                    if (IsZip(block, n)) tail = new byte[Block];
                    else if (!IsRar5(block, n))
                        throw new InvalidDataException();
                }
                if (n > length - consumed) throw new InvalidDataException();
                consumed += n;
                if (tail != null && length - consumed < tail.Length)
                {
                    int limit = tail.Length - (int)(length - consumed);
                    int bytes = Math.Min(n, limit);
                    Buffer.BlockCopy(block, n - bytes, tail, limit - bytes, bytes);
                }
                return n;
            }

            private void Check(int status)
            {
                if (failure != null) throw failure;
                if (status != 0) throw new InvalidDataException();
            }

            public bool Next(out IntPtr entry)
            {
                int status = Native.archive_read_next_header(handle, out entry);
                if (status == 1 && failure == null) return false;
                Check(status);
                return true;
            }

            public int Read(byte[] buffer)
            {
                long n = Native.archive_read_data(handle, buffer, buffer.Length);
                Check(n < 0 || n > buffer.Length ? -1 : 0);
                return (int)n;
            }

            public void Record(string name)
            {
                if (tail == null) return;
                if (names.Count >= Block / 46) throw new InvalidDataException();
                names.Add(name.Replace('\\', '/').TrimEnd('/'));
            }

            public void Finish(int count)
            {
                // Drain the parent's remaining metadata and force its end-of-entry CRC check.
                while (Fill() != 0) { }
                if (consumed != length) throw new InvalidDataException();
                if (tail == null) return;

                // Streaming ZIP readers see local headers first. Check the central directory
                // against them before publishing, or defer larger/ambiguous layouts to 7-Zip.
                int Word(int at) => BitConverter.ToUInt16(tail, at);
                uint Dword(int at) => BitConverter.ToUInt32(tail, at);
                int end = tail.Length - 22;
                if (Dword(end) != 0x06054B50 || Dword(end + 4) != 0 || Word(end + 8) != count ||
                    Word(end + 10) != count || Word(end + 20) != 0) throw new InvalidDataException();
                long distance = length - Dword(end + 16);
                if (distance < 22 || distance > tail.Length) throw new InvalidDataException();
                int start = tail.Length - (int)distance, pos = start;
                foreach (string name in names)
                {
                    if (pos > end - 46 || Dword(pos) != 0x02014B50 || Word(pos + 34) != 0 ||
                        (Word(pos + 8) & 1) != 0 || (Word(pos + 38) & 0x40f) != 0)
                        throw new InvalidDataException();
                    int kind = Word(pos + 40) & 0xf000;
                    if (kind != 0 && kind != 0x8000 && kind != 0x4000) throw new InvalidDataException();
                    int n = Word(pos + 28), next = pos + 46 + n + Word(pos + 30) + Word(pos + 32);
                    if (next > end) throw new InvalidDataException();
                    var encoding = (Word(pos + 8) & 0x800) != 0 ? Encoding.UTF8 : Encoding.Default;
                    if (encoding.GetString(tail, pos + 46, n).Replace('\\', '/').TrimEnd('/') != name)
                        throw new InvalidDataException();
                    pos = next;
                }
                if (pos - start != Dword(end + 12)) throw new InvalidDataException();
            }

            public void Dispose()
            {
                if (handle != IntPtr.Zero) Native.archive_read_free(handle);
                if (pin.IsAllocated) pin.Free();
                GC.KeepAlive(callback);
            }
        }

        private static class Zone
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
                uint disposition, uint attributes, IntPtr template);

            public static byte[] Read(string path)
            {
                using (var file = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (file.IsInvalid)
                    {
                        if (Marshal.GetLastWin32Error() == 2) return null;
                        throw new InvalidDataException();
                    }
                    using (var input = new FileStream(file, FileAccess.Read))
                    {
                        if (input.Length > 65536) throw new InvalidDataException();
                        var data = new byte[input.Length];
                        if (input.Read(data, 0, data.Length) != data.Length) throw new InvalidDataException();
                        return data;
                    }
                }
            }

            public static void Write(string path, byte[] data)
            {
                using (var file = CreateFile(path + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
                {
                    if (file.IsInvalid) throw new InvalidDataException();
                    using (var output = new FileStream(file, FileAccess.Write)) output.Write(data, 0, data.Length);
                }
            }
        }

        // Optional Windows system libarchive. Never resolve a DLL in the download directory.
        private static class Native
        {
            private const string Lib = "archiveint.dll";
            internal delegate long ReadCallback(IntPtr a, IntPtr context, out IntPtr data);
            [DllImport(Lib)] internal static extern int archive_version_number();
            [DllImport(Lib)] internal static extern IntPtr archive_read_new();
            [DllImport(Lib)] internal static extern int archive_read_support_format_rar5(IntPtr a);
            [DllImport(Lib)] internal static extern int archive_read_support_format_zip_streamable(IntPtr a);
            [DllImport(Lib)] internal static extern int archive_read_open(IntPtr a, IntPtr context, IntPtr open, ReadCallback read, IntPtr close);
            [DllImport(Lib)] internal static extern int archive_read_next_header(IntPtr a, out IntPtr entry);
            [DllImport(Lib)] internal static extern long archive_read_data(IntPtr a, [Out] byte[] buffer, long size);
            [DllImport(Lib)] internal static extern int archive_read_free(IntPtr a);
            [DllImport(Lib)] internal static extern IntPtr archive_entry_pathname_w(IntPtr e);
            [DllImport(Lib)] internal static extern IntPtr archive_entry_hardlink_w(IntPtr e);
            [DllImport(Lib)] internal static extern IntPtr archive_entry_symlink_w(IntPtr e);
            [DllImport(Lib)] internal static extern int archive_entry_is_encrypted(IntPtr e);
            [DllImport(Lib)] internal static extern int archive_entry_size_is_set(IntPtr e);
            [DllImport(Lib)] internal static extern long archive_entry_size(IntPtr e);
            [DllImport(Lib)] internal static extern long archive_entry_mtime(IntPtr e);
            [DllImport(Lib)] internal static extern ushort archive_entry_filetype(IntPtr e);
        }
    }
}
