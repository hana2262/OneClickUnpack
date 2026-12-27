using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace OneClickUnpack
{
    internal sealed class PasswordException : IOException
    {
        public PasswordException() : base("需要密码、密码不正确或加密数据损坏。") { }
    }

    internal sealed class SevenZip
    {
        private readonly string exe;
        private readonly CancellationToken token;
        private static readonly Regex Percent = new Regex(@"^\s*(\d{1,3})%");
        private static readonly Regex UnixLink = new Regex(@"^Attributes = .*l[rwx-]{9}");
        private static readonly Regex Device = new Regex(@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)", RegexOptions.IgnoreCase);
        internal static bool ReservedName(string part) => Device.IsMatch(part);

        public SevenZip(string exe, CancellationToken token)
        {
            this.exe = exe;
            this.token = token;
        }

        public long Check(string entry, string parent, string password, out bool canStream)
        {
            long size = 0;
            string item = null;
            int count = 0;
            bool listing = false, supported = false, encrypted = false;
            Run("l -slt -bsp0", entry, password, line =>
            {
                if (!listing)
                {
                    const string missing = "ERROR = Missing volume : ";
                    if (line.StartsWith(missing, StringComparison.Ordinal))
                        throw new InvalidDataException("缺少分卷 " + line.Substring(missing.Length));
                    if (line == "----------") listing = true;
                    if (line == "Type = 7z" || line == "Type = zip" || line == "Type = Rar" || line == "Type = Rar5")
                        supported = true;
                    return;
                }

                if (line.StartsWith("Path = ", StringComparison.Ordinal))
                {
                    if (++count > 500000) throw new InvalidDataException("单个压缩包的文件数超过 50 万，已停止。");
                    string name = item = line.Substring(7);
                    if (name.StartsWith("\\") || name.StartsWith("/") || name.Contains(":"))
                        throw new InvalidDataException("包内包含绝对路径或数据流，已停止。");
                    foreach (string part in name.Split('\\', '/'))
                    {
                        if (part.TrimEnd() == ".." || Device.IsMatch(part))
                            throw new InvalidDataException("包内包含不安全的文件路径，已停止。");
                    }
                }
                else if (line.StartsWith("Size = ", StringComparison.Ordinal))
                {
                    long bytes;
                    if (!long.TryParse(line.Substring(7), out bytes) || bytes < 0 || bytes > long.MaxValue - size)
                        throw new InvalidDataException("无法确认解压大小。");
                    size += bytes;
                }
                else if (line == "Encrypted = +") encrypted = true;
                else if (line == "Alternate Stream = +" || UnixLink.IsMatch(line) ||
                         (line.StartsWith("Symbolic Link = ") || line.StartsWith("Hard Link = ")) && !line.EndsWith("= "))
                    throw new InvalidDataException("包内包含链接或备用数据流，已停止。");
            });
            if (!supported || !listing)
                throw new InvalidDataException("无法识别压缩包，请检查格式及分卷是否齐全。");
            if (encrypted && string.IsNullOrEmpty(password)) throw new PasswordException();

            string root = Path.GetPathRoot(parent);
            if (!root.StartsWith(@"\\") && size > new DriveInfo(root).AvailableFreeSpace - 128L * 1024 * 1024)
                throw new IOException($"磁盘空间不足。本层需约 {size / 1073741824.0:F2} GB，另预留 128 MB。");
            canStream = !encrypted && count == 1 && size > 0 && Archive.CanStream(item);
            return size;
        }

        public void Pipe(string entry, string password, Action<Stream> consume)
        {
            Run("x -so -bso0 -bsp0 -snl- -snh- -sns-", entry, password, null, consume);
        }

        public void Extract(string entry, string dest, string password, Action<int> progress, Action<long> transferred)
        {
            string command = "x -y -aou -snz -snl- -snh- -sns- -o\"" + dest + "\"";
            if (transferred != null)
            {
                Run(command + " -bso0 -bsp0", entry, password, null, transferred: transferred);
                return;
            }
            int last = -1;
            Run(command + " -bsp1", entry, password, line =>
            {
                Match match = Percent.Match(line);
                if (!match.Success) return;
                int value = int.Parse(match.Groups[1].Value);
                if (value != last && value <= 100) progress(last = value);
            });
        }

        private void Run(string command, string entry, string password, Action<string> read,
            Action<Stream> consume = null, Action<long> transferred = null)
        {
            var info = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe),
                Arguments = command + " -sccUTF-8 -spd -bse2 -- \"" + entry + "\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var errors = new StringBuilder();
            using (var process = new Process { StartInfo = info })
            {
                process.ErrorDataReceived += (sender, e) =>
                {
                    if (errors.Length < 4096 && e.Data != null) errors.AppendLine(e.Data);
                };
                token.ThrowIfCancellationRequested();
                process.Start();
                using (token.Register(() => Stop(process)))
                {
                    try
                    {
                        process.BeginErrorReadLine();
                        // No password in process arguments, environment, or logs.
                        using (var input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)))
                            input.WriteLine(password ?? "");
                        if (consume != null) consume(process.StandardOutput.BaseStream);
                        else if (transferred != null)
                        {
                            var drain = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                            while (!process.WaitForExit(250))
                            {
                                token.ThrowIfCancellationRequested();
                                if (GetProcessIoCounters(process.Handle, out var io)) transferred(io.Written);
                            }
                            drain.GetAwaiter().GetResult();
                        }
                        else
                        {
                            string line;
                            while ((line = process.StandardOutput.ReadLine()) != null)
                            {
                                token.ThrowIfCancellationRequested();
                                read(line);
                            }
                        }
                        process.WaitForExit();
                    }
                    catch
                    {
                        Stop(process);
                        process.WaitForExit();
                        token.ThrowIfCancellationRequested();
                        throw;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (process.ExitCode == 0) return;
                string error = errors.ToString().Replace(entry, "").ToLowerInvariant();
                if (error.Contains("missing volume") || error.Contains("unexpected end"))
                    throw new InvalidDataException("分卷缺失或下载不完整，请检查所有分卷。");
                if (error.Contains("wrong password") || error.Contains("cannot open encrypted archive") ||
                    error.Contains("data error in encrypted file")) throw new PasswordException();
                if (error.Contains("not enough space") || error.Contains("0x80070070")) throw new IOException("磁盘空间不足。");
                if (error.Contains("access is denied")) throw new IOException("无法写入，请检查文件权限。");
                throw new InvalidDataException($"解压失败，请检查压缩包是否损坏、格式是否受支持或分卷是否齐全（7-Zip {process.ExitCode}）。");
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct IoCounters { public long Reads, Writes, Other, BytesRead, Written, OtherBytes; }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool GetProcessIoCounters(IntPtr handle, out IoCounters counters);

        private static void Stop(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }
    }
}
