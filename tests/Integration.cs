using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace OneClickUnpack
{
    internal static class Integration
    {
        const string Payload = "游戏 数据.bin";
        static readonly byte[] Data = new byte[16811];
        static string sevenZip, root, source;
        static int passed;

        static int Main(string[] args)
        {
            try
            {
                sevenZip = Path.GetFullPath(args[0]);
                root = Path.GetFullPath(args[1]);
                Directory.CreateDirectory(root);
                Check(!Directory.EnumerateFileSystemEntries(root).Any(), "测试目录必须为空");
                source = Directory.CreateDirectory(Path.Combine(root, "中文 样本")).FullName;
                RunTests();
                Console.WriteLine($"PASS  {passed} 项集成测试");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL  " + ex.Message);
                return 1;
            }
        }

        static void RunTests()
        {
            new Random(2262).NextBytes(Data);
            File.WriteAllBytes(Path.Combine(source, Payload), Data);
            string inner = Pack("内层.zip", Payload);
            string middle = Pack("第二 层.7z", "内层.zip");
            string volumes = Directory.CreateDirectory(Path.Combine(source, "分卷")).FullName;
            Pack(@"分卷\安装包.7z", "第二 层.7z", "-v4k");
            Pack(@"分卷\安装包.zip", Payload, "-v4k");
            string[] parts = Directory.GetFiles(volumes, "安装包.7z.*").OrderBy(f => f).ToArray();
            string[] zipParts = Directory.GetFiles(volumes, "安装包.zip.*").OrderBy(f => f).ToArray();
            Check(parts.Length >= 3 && zipParts.Length >= 3, "未生成足够的分卷");
            string bundle = Pack("套件.zip", "分卷");
            string broken = Path.Combine(source, "损坏.zip");
            File.WriteAllText(broken, "invalid");
            string partial = Pack("外层有效.7z", "损坏.zip");
            const string zipPass = "demo \"@& 123";
            const string headerPass = "测试 口令@123";
            string encryptedZip = Pack("加密.zip", Payload, "-mem=AES256", zipPass);
            string encrypted7z = Pack("加密文件名.7z", Payload, "-mhe=on", headerPass);
            string protectedBundle = Pack("嵌套加密.zip", "加密文件名.7z");
            string lockedMiddle = Pack("加密中层.7z", "加密文件名.7z", "-mhe=on", headerPass);
            string lockedOuter = Pack("多重加密.zip", "加密中层.7z", "-mem=AES256", zipPass);
            string mixed = Directory.CreateDirectory(Path.Combine(source, "混合下载")).FullName;
            string jpg = Path.Combine(mixed, "实际是加密包.jpg");
            string bare = Path.Combine(mixed, "没后缀的包");
            File.Copy(encrypted7z, jpg);
            File.Copy(inner, bare);
            using (var image = new System.Drawing.Bitmap(2, 2))
                image.Save(Path.Combine(mixed, "真实图片.jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
            File.WriteAllText(Path.Combine(mixed, "说明.txt"), "sample");
            File.Copy(jpg, Path.Combine(source, "单一文件.jpg"));
            string onlyJpg = Pack("仅含改名包.zip", "单一文件.jpg");
            Pack("混合中层.7z", "混合下载");
            string wrapped = Pack("混合外层.zip", "混合中层.7z");
            string assets = Directory.CreateDirectory(Path.Combine(source, "资源")).FullName;
            foreach (string ext in new[] { ".jar", ".apk", ".pak", ".docx" })
                File.Copy(inner, Path.Combine(assets, "保留" + ext));
            string resources = Pack("包含资源.zip", "资源");
            string unsafeZip = Path.Combine(source, "越界.zip");
            using (var archive = new ZipArchive(File.Create(unsafeZip), ZipArchiveMode.Create))
                archive.CreateEntry("../escaped.txt").Open().Dispose();
            var originals = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
                .ToDictionary(path => path, File.ReadAllBytes);

            Test("ZIP 唯一内层是改名为 JPG 的加密 7z", () =>
            {
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.Passwords[1] = headerPass;
                var result = extractor.Run(new[] { onlyJpg }, Output(), "");
                Check(result.Completed == 2 && !result.Errors.Any(), $"应解开两层，实际 {result.Completed} 层");
                VerifyFile(result.Outputs.Single(), "单一文件.jpg", originals[jpg]);
                VerifyFile(result.FinalFolders.Single(), Payload, Data);
            });
            Test("直接选择改名为 JPG 的 7z", () => Run(new[] { jpg }, password: headerPass));
            Test("直接选择无后缀 ZIP", () => Run(new[] { bare }));
            Test("目录识别改名包和无后缀包，跳过真图片及说明", () =>
                Run(new[] { mixed }, count: 2, password: headerPass));
            Test("多层目录识别改名包和无后缀包，保留普通文件", () =>
            {
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.Passwords[2] = headerPass;
                var result = extractor.Run(new[] { wrapped }, Output(), "");
                Check(result.Completed == 4 && result.FinalFolders.Count == 2 && !result.Errors.Any(), "多层识别错误");
                foreach (string leaf in result.FinalFolders) VerifyFile(leaf, Payload, Data);
                foreach (string file in Directory.GetFiles(mixed))
                    VerifyFile(result.Outputs.Single(), Path.GetFileName(file), originals[file]);
            });
            Test("不递归拆开使用 ZIP 格式的 JAR、APK、PAK 和 DOCX", () =>
            {
                string output = Run(new[] { resources }, filesPerOutput: 0).Single();
                foreach (string file in Directory.GetFiles(assets))
                    VerifyFile(output, Path.GetFileName(file), originals[file]);
            });
            Test("三层嵌套和中间卷", () =>
            {
                string output = Run(new[] { parts[1] }).Single();
                VerifyFile(output, "第二 层.7z", originals[middle]);
                VerifyFile(output, "内层.zip", originals[inner]);
            });
            Test("一次选多卷去重", () => Run(parts.Reverse().Concat(parts).ToArray()));
            Test("混选分卷和普通文件", () => Run(new[] { parts[0], Path.Combine(source, Payload) }));
            Test("ZIP 分卷", () => Run(new[] { zipParts[2] }));
            Test("目录含同名不同格式分卷", () => Run(new[] { volumes }, count: 2));
            Test("内层多组分卷", () => Run(new[] { bundle }, filesPerOutput: 2));
            Test("重复解压保留旧结果", () =>
            {
                string first = Run(new[] { inner }).Single();
                string marker = Path.Combine(first, "保留.txt");
                File.WriteAllText(marker, "keep");
                string second = Run(new[] { inner }).Single();
                Check(!string.Equals(first, second, StringComparison.OrdinalIgnoreCase), "复用了已有目录");
                Check(File.ReadAllText(marker) == "keep", "修改了旧文件");
                VerifyFile(first, Payload, Data);
            });
            Test("缺首卷", () => Missing(parts, 0));
            Test("缺中间卷", () => Missing(zipParts, 1));
            Test("损坏包与正常包独立处理", () => Run(new[] { broken, inner }, errors: true));
            Test("内层失败仍保留外层", () =>
            {
                string output = Run(new[] { partial }, errors: true, filesPerOutput: 0).Single();
                VerifyFile(output, "损坏.zip", originals[broken]);
            });
            Test("ZIP AES 口令", () => Run(new[] { encryptedZip }, password: zipPass));
            Test("嵌套 7z 中文口令和加密文件名", () => Run(new[] { protectedBundle }, password: headerPass));
            Test("文件头密码错误", () => Run(new[] { encrypted7z }, count: 0, errors: true, password: "wrong@123"));
            Test("ZIP 密码错误清理残缺输出", () => Run(new[] { encryptedZip }, count: 0, errors: true, password: "wrong@123"));
            Test("未输入口令", () => Run(new[] { encryptedZip }, count: 0, errors: true));
            Test("错误口令后重新输入并在下一包复用", () =>
            {
                int asked = 0;
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.AskPassword = (_, depth, retry) =>
                {
                    Check(depth == 1 && retry && ++asked == 1, "口令提示次数不符");
                    return headerPass;
                };
                var result = extractor.Run(new[] { encrypted7z, protectedBundle }, Output(), "wrong");
                Check(asked == 1 && result.Outputs.Count == 2 && !result.Errors.Any(), "重试失败");
                foreach (string dir in result.Outputs) VerifyFile(dir, Payload, Data);
            });
            Test("预填两层不同口令，第三层继承第二层", () =>
            {
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.Passwords[1] = headerPass;
                var result = extractor.Run(new[] { lockedOuter }, Output(), zipPass);
                Check(result.Completed == 3 && !result.Errors.Any(), "分层预填口令未生效");
                Check(File.Exists(Path.Combine(result.FinalFolders.Single(), Payload)), "未定位到最内层");
                VerifyFile(result.Outputs.Single(), Payload, Data);
                Check(extractor.Passwords.All(string.IsNullOrEmpty), "预填口令未清除");
            });
            Test("逐层询问并复用内层口令，临时任务不留明文", () =>
            {
                string output = Output();
                int asked = 0;
                var log = new List<string>();
                var extractor = new Extractor(sevenZip, log.Add, _ => { }, CancellationToken.None);
                extractor.AskPassword = (file, depth, retry) =>
                {
                    Check(++asked == depth && depth <= 2 && retry == (depth == 2), "分层询问顺序或重试状态错误");
                    Check(file == Path.GetFileName(depth == 1 ? lockedOuter : lockedMiddle), "询问的压缩包错误");
                    return depth == 1 ? zipPass : headerPass;
                };
                var result = extractor.Run(new[] { lockedOuter }, output, "");
                Check(asked == 2 && result.Completed == 3 && !result.Errors.Any(), "分层补填口令未生效");
                VerifyFile(result.Outputs.Single(), Payload, Data);
                Check(extractor.Passwords.All(string.IsNullOrEmpty), "临时口令未清除");
                Check(!log.Any(line => line.Contains(zipPass) || line.Contains(headerPass)), "日志泄露分层口令");
                var files = Directory.GetFiles(output, "*", SearchOption.AllDirectories);
                Check(files.Length == 3, "临时任务产生了额外文件");
                foreach (string file in files) CheckNoPlaintext(file, zipPass, headerPass);
            });
            Test("跳过加密内层保留外层结果", () =>
            {
                int asked = 0;
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.AskPassword = (_, depth, retry) =>
                {
                    Check(++asked == 1 && depth == 2 && retry, "未准确跳过第二层");
                    return null;
                };
                var result = extractor.Run(new[] { lockedOuter }, Output(), zipPass);
                Check(asked == 1 && result.Completed == 1 && result.Errors.Count == 1, "跳过结果不符");
                VerifyFile(result.Outputs.Single(), Path.GetFileName(lockedMiddle), originals[lockedMiddle]);
                VerifyFile(result.Outputs.Single(), Payload, Data, 0);
                Check(extractor.Passwords.All(string.IsNullOrEmpty), "跳过后口令未清除");
            });
            Test("口令方案加密保存、重载、更新和删除", TestPasswordStore);
            Test("关闭递归只解首层", () =>
            {
                var extractor = new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None);
                extractor.Recursive = false;
                var result = extractor.Run(new[] { middle }, Output(), "");
                Check(!result.Errors.Any(), "单层解压失败");
                VerifyFile(result.Outputs.Single(), "内层.zip", originals[inner]);
                VerifyFile(result.Outputs.Single(), Payload, Data, 0);
            });
            Test("拒绝越界路径", () =>
            {
                Run(new[] { unsafeZip }, count: 0, errors: true);
                Check(!Directory.EnumerateFiles(root, "escaped.txt", SearchOption.AllDirectories).Any(), "文件越界");
            });
            Test("收到进度后取消任务", () =>
            {
                string output = Output();
                using (var cancel = new CancellationTokenSource())
                {
                    var extractor = new Extractor(sevenZip, _ => { }, p => { if (p == 0) cancel.Cancel(); }, cancel.Token);
                    try { extractor.Run(new[] { parts[0] }, output, ""); }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                    {
                        Check(!Directory.EnumerateFileSystemEntries(output).Any(), "取消后留下残缺文件");
                        return;
                    }
                    throw new Exception("未响应取消");
                }
            });
            Test("所有源文件保持原样", () =>
            {
                foreach (var pair in originals)
                    Check(File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value), "源文件已更改 " + pair.Key);
            });
        }

        static string Output() => Directory.CreateDirectory(Path.Combine(root, "输出 " + passed)).FullName;

        static void TestPasswordStore()
        {
            string dir = Output();
            string path = Path.Combine(dir, "profiles.dat");
            const string name = "测试方案-A";
            var values = new[] { "Top-5298", "中层-B176", "", null };
            var store = new PasswordStore(path);
            Check(!store.Names.Any() && !File.Exists(path), "空方案不应创建文件");
            store.Set(name, values);
            CheckNoPlaintext(path, name, values[0], values[1]);
            store = new PasswordStore(path);
            Check(store.Names.Single() == name && store.Get(name).SequenceEqual(values), "解密重载结果不符");
            store.Set("备用", values);
            var updated = store.Get(name);
            updated[0] = "Changed-7531";
            Check(store.Get(name)[0] == values[0], "编辑副本影响已保存方案");
            store.Set(name, updated);
            CheckNoPlaintext(path, name, updated[0], values[0], values[1]);
            store = new PasswordStore(path);
            Check(store.Get(name).SequenceEqual(updated) && store.Get("备用").SequenceEqual(values), "方案更新错误");
            store.Set(name, null);
            store = new PasswordStore(path);
            Check(store.Get(name) == null && store.Names.Single() == "备用", "删除影响其他方案");
            store.Set("备用", null);
            Check(!store.Names.Any() && !Directory.EnumerateFileSystemEntries(dir).Any(), "删除后仍有存档或临时文件");
        }

        static void CheckNoPlaintext(string file, params string[] secrets)
        {
            byte[] data = File.ReadAllBytes(file);
            string utf8 = Encoding.UTF8.GetString(data);
            string utf16 = Encoding.Unicode.GetString(data);
            Check(!secrets.Any(s => utf8.Contains(s) || utf16.Contains(s)), "文件中出现明文口令或方案名");
        }

        static List<string> Run(string[] inputs, int count = 1, bool errors = false,
            int filesPerOutput = 1, string password = "")
        {
            var log = new List<string>();
            string parent = Output();
            var extractor = new Extractor(sevenZip, log.Add, _ => { }, CancellationToken.None);
            var result = extractor.Run(inputs, parent, password);
            Check(password.Length == 0 || !log.Concat(result.Errors).Any(line => line.Contains(password)), "日志泄露口令");
            Check(result.Outputs.Count == count && result.Errors.Any() == errors,
                $"预期 {count} 个结果，实际 {result.Outputs.Count} 个，错误 {string.Join(" / ", result.Errors)}");
            if (count == 0) Check(!Directory.EnumerateFileSystemEntries(parent).Any(), "失败后留下残缺文件");
            foreach (string path in result.Outputs) VerifyFile(path, Payload, Data, filesPerOutput);
            return result.Outputs;
        }

        static void Missing(string[] parts, int index)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "缺卷" + index)).FullName;
            foreach (string file in parts.Where((_, i) => i != index))
                File.Copy(file, Path.Combine(dir, Path.GetFileName(file)));
            Run(new[] { dir }, count: 0, errors: true);
        }

        static void VerifyFile(string dir, string name, byte[] expected, int count = 1)
        {
            var files = Directory.GetFiles(dir, name, SearchOption.AllDirectories);
            Check(files.Length == count, $"{name} 预期 {count} 份，实际 {files.Length} 份");
            foreach (string file in files)
                Check(File.ReadAllBytes(file).SequenceEqual(expected), "文件内容不符 " + file);
        }

        static string Pack(string name, string input, string options = "", string password = null)
        {
            string passwordFlag = password == null ? "" : "-p";
            var info = new ProcessStartInfo(sevenZip,
                $"a -mx=0 -bso0 -sccUTF-8 {options} {passwordFlag} -- \"{name}\" \"{input}\"")
            {
                WorkingDirectory = source, UseShellExecute = false, RedirectStandardInput = true
            };
            using (var process = Process.Start(info))
            {
                if (password != null)
                {
                    var bytes = Encoding.UTF8.GetBytes(password + "\n" + password + "\n");
                    process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                }
                process.StandardInput.Close();
                process.WaitForExit();
                Check(process.ExitCode == 0, "样本生成失败 " + name);
            }
            return Path.Combine(source, name);
        }

        static void Test(string name, Action action)
        {
            Console.Write("TEST  " + name + "  ");
            action();
            passed++;
            Console.WriteLine("OK");
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }
    }
}
