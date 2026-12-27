using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;

namespace OneClickUnpack
{
    internal sealed class ExtractionResult
    {
        public readonly List<string> Outputs = new List<string>();
        public readonly List<string> Errors = new List<string>();
        public int Completed;
        public readonly List<string> FinalFolders = new List<string>();
    }

    internal sealed class Extractor
    {
        public const int MaxDepth = 8;
        private const int MaxArchives = 128;
        private readonly SevenZip engine;
        private readonly Action<string> log;
        private readonly Action<int> progress;
        private readonly CancellationToken token;
        public PasswordStore Store { get; set; }
        private string taskPassword;
        private int attempts;
        public bool Recursive = true;
        public Func<string, int, bool, string> AskPassword;
        public ExtractionResult Result { get; private set; }

        public Extractor(string sevenZipExe, Action<string> log, Action<int> progress, CancellationToken token)
        {
            engine = new SevenZip(sevenZipExe, token);
            this.log = log;
            this.progress = progress;
            this.token = token;
        }

        public ExtractionResult Run(string[] inputs, string outputParent, string password)
        {
            Result = new ExtractionResult();
            taskPassword = password;
            attempts = 0;
            try
            {
                token.ThrowIfCancellationRequested();
                log("正在查找压缩包和分卷…");
                var groups = Archive.Find(inputs, false, token);
                if (groups.Count == 0) Error("未找到压缩包，请选择包含 ZIP、RAR 或 7Z 的目录。");
                foreach (var group in groups)
                {
                    if (LimitReached()) break;
                    string parent = string.IsNullOrEmpty(outputParent) ? Path.GetDirectoryName(group.Entry) : Path.GetFullPath(outputParent);
                    Unpack(group, parent, 1, taskPassword, !string.IsNullOrEmpty(password));
                }
                return Result;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                Error(ex.Message);
                return Result;
            }
            finally { taskPassword = null; }
        }

        private static bool IsFileError(Exception ex)
        {
            return ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                   ex is ArgumentException || ex is NotSupportedException || ex is Win32Exception;
        }

        private void Error(string message)
        {
            Result.Errors.Add(message);
            log("未完成 · " + message);
        }

        private bool LimitReached()
        {
            if (attempts < MaxArchives) return false;
            if (attempts++ == MaxArchives) Error($"本次最多处理 {MaxArchives} 个压缩包，其余已跳过。");
            return true;
        }

        private void Unpack(Archive archive, string parent, int depth, string inherited, bool manual = false)
        {
            token.ThrowIfCancellationRequested();
            attempts++;
            string file = Path.GetFileName(archive.Entry);
            progress(-1);
            string detected = archive.DetectedFormat == null ? "" : $"（文件头为 {archive.DetectedFormat}）";
            log($"第 {depth} 层 · {file}{detected}");
            try
            {
                if (!File.Exists(archive.Entry))
                    throw new FileNotFoundException($"缺少入口文件 {file}，请把所有分卷放在同一目录。");
                if ((File.GetAttributes(archive.Entry) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("请直接选择原始压缩包，不能使用链接。");
                Directory.CreateDirectory(parent);
                string output;
                string password = inherited;
                if (!manual && Store != null)
                {
                    string match = Store.Match(file, out bool ambiguous);
                    if (ambiguous) password = null;
                    else if (match != null && (Store.Keyword(match) != "*" || string.IsNullOrEmpty(inherited)))
                        password = Store.Get(match);
                }
                while (true)
                {
                    try
                    {
                        engine.Check(archive.Entry, parent, password);
                        output = ExtractToNewFolder(archive, parent, password);
                        break;
                    }
                    catch (PasswordException) when (AskPassword != null)
                    {
                        string answer = AskPassword(file, depth, !string.IsNullOrEmpty(password));
                        if (string.IsNullOrEmpty(answer)) throw;
                        password = answer;
                        manual = true;
                    }
                }
                if (depth == 1)
                {
                    Result.Outputs.Add(output);
                    if (manual) taskPassword = password;
                }
                Result.Completed++;
                progress(100);
                log("已解压 · " + output);
                // Snapshot before processing so the next level's outputs aren't rediscovered.
                var children = Recursive ? Archive.Find(new[] { output }, true, token) : null;
                if (children == null || children.Count == 0)
                {
                    Result.FinalFolders.Add(output);
                    return;
                }
                if (depth >= MaxDepth)
                {
                    Error($"已到第 {MaxDepth} 层，剩余压缩包保留在 {output}");
                    return;
                }
                foreach (var child in children)
                {
                    if (LimitReached()) break;
                    Unpack(child, Path.GetDirectoryName(child.Entry), depth + 1, password);
                }
            }
            catch (Exception ex) when (IsFileError(ex)) { Error(file + " · " + ex.Message); }
        }

        private string ExtractToNewFolder(Archive archive, string parent, string password)
        {
            string stage = Path.Combine(parent, ".unpack-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            bool moved = false;
            try
            {
                progress(0);
                engine.Extract(archive.Entry, stage, password, progress);
                token.ThrowIfCancellationRequested();
                string name = archive.Name.TrimEnd('.', ' ');
                if (name.Length == 0) name = "解压结果";
                for (int i = 1; ; i++)
                {
                    string output = Path.Combine(parent, i == 1 ? name : $"{name} ({i})");
                    if (Directory.Exists(output) || File.Exists(output)) continue;
                    Directory.Move(stage, output);
                    moved = true;
                    return output;
                }
            }
            finally
            {
                if (!moved)
                {
                    try { RemoveStage(stage); }
                    catch (Exception ex) when (IsFileError(ex)) { log("临时文件未清理 · " + stage); }
                }
            }
        }

        private static void RemoveStage(string path)
        {
            var dir = new DirectoryInfo(path);
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                foreach (var item in dir.EnumerateFileSystemInfos())
                {
                    if ((item.Attributes & FileAttributes.Directory) != 0) RemoveStage(item.FullName);
                    else
                    {
                        if ((item.Attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) == FileAttributes.ReadOnly)
                            item.Attributes &= ~FileAttributes.ReadOnly;
                        item.Delete();
                    }
                }
            }
            dir.Delete();
        }
    }
}
