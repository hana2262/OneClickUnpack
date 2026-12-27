using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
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
                var extractor = WithPassword(headerPass, "单一文件.JPG");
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
                var extractor = WithPassword(headerPass, "实际是加密包");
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
            Test("外层显式密码优先，内层按关联选择，第三层继承第二层", () =>
            {
                var extractor = WithPassword(headerPass, "加密中层");
                extractor.Store.Set("外层旧密码", "incorrect", "多重加密");
                var result = extractor.Run(new[] { lockedOuter }, Output(), zipPass);
                Check(result.Completed == 3 && !result.Errors.Any(), "显式密码、关联或继承未生效");
                Check(File.Exists(Path.Combine(result.FinalFolders.Single(), Payload)), "未定位到最内层");
                VerifyFile(result.Outputs.Single(), Payload, Data);
            });
            Test("唯一文件名关联忽略大小写，优先于默认密码", () =>
            {
                var extractor = WithPassword(headerPass, "文件名.7Z");
                extractor.Store.Set("默认", zipPass, "*");
                Check(extractor.Store.Match("加密文件名.7z") == "常用", "未命中唯一显式关键词");
                Check(extractor.Store.Match("加密.zip") == "默认", "未命中显式指定的默认密码");
                var result = extractor.Run(new[] { encrypted7z, encryptedZip }, Output(), "");
                Check(result.Outputs.Count == 2 && !result.Errors.Any(), "未按文件名独立匹配");
                foreach (string dir in result.Outputs) VerifyFile(dir, Payload, Data);
            });
            Test("多个关键词冲突时等待手选，不降级为默认密码", () =>
            {
                var extractor = WithPassword(headerPass, "文件名");
                extractor.Store.Set("另一项", zipPass, "加密");
                extractor.Store.Set("默认", headerPass, "*");
                Check(extractor.Store.Match("加密文件名.7z") == null, "冲突时不应挑选密码");
                VerifyManualChoice(extractor, encrypted7z, "常用", false);
            });
            Test("关联密码错误后等待手选，不自动改用库中正确密码", () =>
            {
                var extractor = WithPassword(zipPass, "加密文件名");
                extractor.Store.Set("手动选择", headerPass);
                VerifyManualChoice(extractor, encrypted7z, "手动选择", true);
                Check(extractor.Store.Get("常用") == zipPass, "手动选择不应改写关联");
            });
            Test("无关键词的正确密码只供手选", () =>
            {
                var extractor = WithPassword(headerPass, "");
                Check(extractor.Store.Match("加密文件名.7z") == null, "未指定关联却命中");
                VerifyManualChoice(extractor, encrypted7z, "常用", false);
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
                extractor.AskPassword = null;
                var next = extractor.Run(new[] { encrypted7z }, output, "");
                Check(next.Completed == 0 && next.Errors.Count == 1, "临时密码泄露到下次任务");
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
                extractor.AskPassword = null;
                Check(extractor.Run(new[] { encryptedZip }, Output(), "").Completed == 0, "跳过后口令未清除");
            });
            Test("常用密码加密重载、同名更新和删除", TestPasswordStore);
            Test("重复关键词和重复默认密码均拒绝保存", TestDuplicateKeywords);
            Test("旧版密码首次编辑时迁移，保留所有非空密码", TestLegacyStore);
            Test("拒绝覆盖被篡改的密码库", TestTamperedStore);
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
            Test("传输速度采样和剩余时间向上取整", () =>
            {
                var meter = new TransferMeter();
                meter.Report(0, 1_200_000_000, 0);
                meter.Report(50_000_000, 1_200_000_000, 0.25);
                Check(meter.Describe(0.25) == TransferMeter.Sampling, "采样不足时提前给出了速度");
                meter.Report(100_000_000, 1_200_000_000, 0.5);
                string status = meter.Describe(0.5);
                Check(status.StartsWith($"{200.0:F1} MB/s") && status.EndsWith("6 秒"), "速度或剩余时间不符");
            });
            Test("传输停滞、恢复和切换阶段时重置速度", () =>
            {
                var meter = new TransferMeter();
                meter.Report(0, 100_000_000, 0);
                meter.Report(20_000_000, 100_000_000, 1);
                string idle = meter.Describe(5);
                Check(idle.StartsWith("0 MB/s") && idle.Contains("待估算"), "停滞后仍显示旧速度或预计时间");
                meter.Report(20_000_000, 100_000_000, 5);
                meter.Report(25_000_000, 100_000_000, 5.5);
                Check(meter.Describe(5.5).StartsWith($"{10.0:F1} MB/s"), "恢复后混入过期样本");
                meter.Report(0, 100_000_000, 6);
                Check(meter.Describe(6.1) == TransferMeter.Sampling, "字节数回退后未重新采样");
                meter.Report(500_000, 0, 7);
                Check(meter.Describe(7.1) == TransferMeter.Sampling, "阶段大小变化后未重新采样");
                meter.Report(1_000_000, 0, 7.5);
                Check(meter.Describe(7.5).Contains("大小未知"), "未知大小时给出了预计时间");
            });
            TestFastMode(zipPass);
            Test("所有源文件保持原样", () =>
            {
                foreach (var pair in originals)
                    Check(File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value), "源文件已更改 " + pair.Key);
            });
        }

        static string Output() => Directory.CreateDirectory(Path.Combine(root, "输出 " + passed)).FullName;

        static void TestFastMode(string zipPass)
        {
            const string payload = "stream.bin";
            var bytes = new byte[2 * 1024 * 1024 + 37];
            new Random(721).NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(source, payload), bytes);
            string leaf = Pack("fast-inner.zip", payload);
            File.WriteAllText(Path.Combine(source, "fast-note.txt"), "keep");
            string withNote = Pack("with-note.zip", "fast-*");
            string two = Pack("double.zip", "fast-inner.zip");
            string three = Pack("triple.zip", "double.zip");
            byte[] innerBytes = File.ReadAllBytes(leaf);
            byte[] middleBytes = File.ReadAllBytes(two);
            bool available = StreamArchive.Available;
            if (!available) Console.WriteLine("INFO  无流式解压组件，验证普通解压回退");

            Extractor Fast() => new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None) { FastMode = true };

            string VerifyChain(string input, int depth, long skipped)
            {
                var extractor = Fast();
                int updates = 0;
                extractor.Transfer = (done, total) =>
                {
                    if (done > 0 && total >= done) updates++;
                };
                var result = extractor.Run(new[] { input }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == depth, "纯 ZIP 链解压或计数错误");
                string top = result.Outputs.Single();
                VerifyFile(top, payload, bytes);
                if (available)
                {
                    Check(result.SkippedBytes == skipped, $"省写字节预期 {skipped}，实际 {result.SkippedBytes}");
                    Check(result.FinalFolders.Single() == top && File.Exists(Path.Combine(top, payload)), "结果未直接写入顶层");
                    Check(Directory.EnumerateFileSystemEntries(top).Count() == 1, "快速模式遗留中间文件或目录");
                    Check(updates > 0, "未收到有效字节进度");
                }
                else
                {
                    Check(result.SkippedBytes == 0, "回退不应累计省写字节");
                    VerifyFile(top, "fast-inner.zip", innerBytes);
                }
                return top;
            }

            Test("快速解压两层 ZIP，重复运行不覆盖", () =>
            {
                string first = VerifyChain(two, 2, innerBytes.LongLength);
                string marker = Path.Combine(first, "keep.txt");
                File.WriteAllText(marker, "keep");
                string second = VerifyChain(two, 2, innerBytes.LongLength);
                Check(first != second && File.ReadAllText(marker) == "keep", "覆盖了先前的结果");
                VerifyFile(first, payload, bytes);
            });
            Test("快速解压三层 ZIP，累计省去两个中间包", () =>
                VerifyChain(three, 3, innerBytes.LongLength + middleBytes.LongLength));
            Test("内层同名文件回退后自动改名，保留两份内容", () =>
            {
                using (var zip = new ZipArchive(File.Create(Path.Combine(source, "duplicate.zip")), ZipArchiveMode.Create))
                    foreach (byte value in new byte[] { 1, 2 })
                        using (var file = zip.CreateEntry("duplicate.bin").Open()) file.WriteByte(value);
                var input = Pack("wrapped-duplicate.zip", "duplicate.zip");
                var result = Fast().Run(new[] { input }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 2 && result.SkippedBytes == 0, "同名文件未回退");
                var values = Directory.GetFiles(result.FinalFolders.Single(), "*.bin").Select(f => File.ReadAllBytes(f).Single());
                Check(values.OrderBy(b => b).SequenceEqual(new byte[] { 1, 2 }), "同名文件未全部保留");
            });
            Test("内层仅含普通文本时直接写出", () =>
            {
                File.WriteAllBytes(Path.Combine(source, "regular.txt"), Data);
                string zip = Pack("plain.zip", "regular.txt");
                string input = Pack("wrapped-plain.zip", "plain.zip");
                var result = Fast().Run(new[] { input }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 2, "普通文本失败");
                if (available) Check(result.SkippedBytes == new FileInfo(zip).Length, "把普通文本误当作新一层");
                VerifyFile(result.FinalFolders.Single(), "regular.txt", Data);
            });
            Test("关闭快速模式保留两层中间包", () =>
            {
                var extractor = Fast();
                extractor.FastMode = false;
                var result = extractor.Run(new[] { three }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 3 && result.SkippedBytes == 0, "关闭快速模式未生效");
                string top = result.Outputs.Single();
                VerifyFile(top, "double.zip", middleBytes);
                VerifyFile(top, "fast-inner.zip", innerBytes);
                VerifyFile(top, payload, bytes);
            });
            Test("快速模式仍尊重关闭递归", () =>
            {
                var extractor = Fast();
                extractor.Recursive = false;
                var result = extractor.Run(new[] { two }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 1 && result.SkippedBytes == 0, "关闭递归时错误展开");
                VerifyFile(result.Outputs.Single(), "fast-inner.zip", innerBytes);
                VerifyFile(result.Outputs.Single(), payload, bytes, 0);
            });
            Test("快速解压收到传输进度后取消，清理临时结果", () =>
            {
                string output = Output();
                using (var cancel = new CancellationTokenSource())
                {
                    var extractor = new Extractor(sevenZip, _ => { },
                        p => { if (!available && p == 0) cancel.Cancel(); }, cancel.Token) { FastMode = true };
                    extractor.Transfer = (done, _) => { if (done > 0) cancel.Cancel(); };
                    try { extractor.Run(new[] { three }, output, ""); }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                    {
                        Check(!Directory.EnumerateFileSystemEntries(output).Any(), "快速模式取消后仍有残留");
                        return;
                    }
                    throw new Exception("未响应快速模式取消");
                }
            });
            Test("加密内层回退并等待手动输入", () =>
            {
                string input = Pack("wrapped-secret.zip", "加密.zip");
                var extractor = Fast();
                int asked = 0;
                extractor.AskPassword = (file, depth, retry) =>
                {
                    Check(++asked == 1 && file == "加密.zip" && depth == 2 && !retry, "加密内层提示错误");
                    return zipPass;
                };
                var result = extractor.Run(new[] { input }, Output(), "");
                Check(asked == 1 && !result.Errors.Any() && result.Completed == 2 && result.SkippedBytes == 0, "加密回退失败");
                VerifyFile(result.Outputs.Single(), "加密.zip", File.ReadAllBytes(Path.Combine(source, "加密.zip")));
                VerifyFile(result.Outputs.Single(), Payload, Data);
            });
            Test("外层同时包含说明和内包，保留所有文件", () =>
            {
                var result = Fast().Run(new[] { withNote }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 2 && result.SkippedBytes == 0, "多文件回退错误");
                string top = result.Outputs.Single();
                VerifyFile(top, "fast-note.txt", Encoding.UTF8.GetBytes("keep"));
                VerifyFile(top, "fast-inner.zip", innerBytes);
                VerifyFile(top, payload, bytes);
            });
            Test("直接展开后仍发现混合目录里的改名包", () =>
            {
                File.Copy(leaf, Path.Combine(source, "mixed-asset.jpg"));
                File.WriteAllText(Path.Combine(source, "mixed-note.txt"), "keep");
                Pack("mixed.zip", "mixed-*");
                var result = Fast().Run(new[] { Pack("wrapped-mixed.zip", "mixed.zip") }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 3, "漏掉内部的改名包");
                string top = result.Outputs.Single();
                VerifyFile(top, "mixed-note.txt", Encoding.UTF8.GetBytes("keep"));
                VerifyFile(top, "mixed-asset.jpg", innerBytes);
                VerifyFile(top, payload, bytes);
            });
            Test("ZIP 中央目录含只读属性时回退保留属性", () =>
            {
                using (var zip = new ZipArchive(File.Create(Path.Combine(source, "readonly.zip")), ZipArchiveMode.Create))
                {
                    var item = zip.CreateEntry("readonly.bin");
                    item.ExternalAttributes = (int)FileAttributes.ReadOnly;
                    using (var file = item.Open()) file.WriteByte(1);
                }
                var result = Fast().Run(new[] { Pack("wrapped-readonly.zip", "readonly.zip") }, Output(), "");
                Check(!result.Errors.Any() && result.Completed == 2 && result.SkippedBytes == 0, "未识别只读属性");
                var path = Path.Combine(result.FinalFolders.Single(), "readonly.bin");
                Check(new FileInfo(path).IsReadOnly, "只读属性丢失");
                File.SetAttributes(path, FileAttributes.Normal);
            });
            Test("快速模式拒绝内层越界路径", () =>
            {
                string input = Pack("wrapped-unsafe.zip", "越界.zip");
                var result = Fast().Run(new[] { input }, Output(), "");
                Check(result.Errors.Any() && !Directory.EnumerateFiles(root, "escaped.txt", SearchOption.AllDirectories).Any(),
                    "越界文件被写出或未报告错误");
            });
            Test("外层校验有效，拒绝内层数据 CRC 错误", () =>
            {
                // Change only the stored payload, then wrap it in a freshly checksummed ZIP.
                byte[] damaged = (byte[])innerBytes.Clone();
                Check(BitConverter.ToUInt16(damaged, 8) == 0, "CRC 样本需要存储模式");
                int offset = 30 + BitConverter.ToUInt16(damaged, 26) + BitConverter.ToUInt16(damaged, 28);
                damaged[offset + bytes.Length / 2] ^= 1;
                File.WriteAllBytes(Path.Combine(source, "bad-crc.zip"), damaged);
                string input = Pack("wrapped-crc.zip", "bad-crc.zip");
                string output = Output();
                var result = Fast().Run(new[] { input }, output, "");
                Check(result.Errors.Any() && !Directory.EnumerateFiles(output, payload, SearchOption.AllDirectories).Any(),
                    "CRC 错误未报告或已交付损坏文件");
            });
        }

        static Extractor WithPassword(string password, string keyword)
        {
            var store = new PasswordStore(Path.Combine(root, "测试密码库 " + passed, "profiles.dat"));
            store.Set("常用", password, keyword);
            return new Extractor(sevenZip, _ => { }, _ => { }, CancellationToken.None) { Store = store };
        }

        static void VerifyManualChoice(Extractor extractor, string archive, string choice, bool wasWrong)
        {
            int asked = 0;
            extractor.AskPassword = (file, depth, retry) =>
            {
                Check(++asked == 1 && file == Path.GetFileName(archive) && depth == 1 && retry == wasWrong,
                    "手动选取的文件或提示状态不符");
                return extractor.Store.Get(choice);
            };
            var result = extractor.Run(new[] { archive }, Output(), "");
            Check(asked == 1 && !result.Errors.Any(), "未等待手动选择或选择后未成功");
            VerifyFile(result.Outputs.Single(), Payload, Data);
        }

        static void TestPasswordStore()
        {
            string dir = Output();
            string path = Path.Combine(dir, "profiles.dat");
            const string name = "测试名称-A", original = "Top-5298", updated = "更新-B176", keyword = "Example-Key";
            var store = new PasswordStore(path);
            Check(!store.Names.Any() && !File.Exists(path), "空密码库不应创建文件");
            store.Set(name, original, keyword);
            CheckNoPlaintext(path, name, original, keyword);
            store = new PasswordStore(path);
            Check(store.Names.Single() == name && store.Get(name) == original && store.Keyword(name) == keyword,
                "解密重载结果不符");
            store.Set("备用", original);
            store.Set(name, updated, "New-Key");
            CheckNoPlaintext(path, name, updated, original, "New-Key");
            store = new PasswordStore(path);
            Check(store.Names.Count() == 2 && store.Get(name) == updated && store.Get("备用") == original, "同名更新错误");
            Check(store.Match("example-key.zip") == null && store.Match("xx-new-key.7z") == name, "关键词未同步更新");
            store.Set(name, null);
            store = new PasswordStore(path);
            Check(store.Get(name) == null && store.Names.Single() == "备用", "删除影响其他密码");
            store.Set("备用", null);
            Check(!store.Names.Any() && !Directory.EnumerateFileSystemEntries(dir).Any(), "删除后仍有存档或临时文件");
        }

        static void TestDuplicateKeywords()
        {
            string path = Path.Combine(Output(), "profiles.dat");
            var store = new PasswordStore(path);
            store.Set("关键词", "first", "Game-Key");
            store.Set("默认", "second", "*");
            byte[] original = File.ReadAllBytes(path);
            foreach (string duplicate in new[] { "game-key", "*" })
            {
                bool rejected = false;
                try { store.Set("重复项", "third", duplicate); }
                catch (ArgumentException) { rejected = true; }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected && store.Get("重复项") == null && File.ReadAllBytes(path).SequenceEqual(original),
                    "重复关联未拒绝或更改了密码库");
            }
        }

        static void TestLegacyStore()
        {
            string path = Path.Combine(Output(), "profiles.dat");
            var legacy = new Dictionary<string, string[]>
            {
                { "旧方案", new[] { "Old-Outer-123", null, "内层-456", "" } },
                { "旧方案 2", new[] { "", "Another-789" } }
            };
            byte[] original;
            using (var buffer = new MemoryStream())
            {
                new DataContractJsonSerializer(legacy.GetType()).WriteObject(buffer, legacy);
                original = ProtectedData.Protect(buffer.ToArray(), null, DataProtectionScope.CurrentUser);
            }
            File.WriteAllBytes(path, original);
            var store = new PasswordStore(path);
            var expected = legacy.Values.SelectMany(p => p).Where(p => !string.IsNullOrEmpty(p)).ToList();
            Check(store.Names.Select(store.Get).OrderBy(p => p).SequenceEqual(expected.OrderBy(p => p)), "迁移遗漏旧密码");
            Check(store.Names.All(n => string.IsNullOrEmpty(store.Keyword(n))), "旧方案不应自动设置关联");
            Check(File.ReadAllBytes(path).SequenceEqual(original), "读取时改写了旧密码库");
            store.Set("新增", "New-Entry-543");
            expected.Add("New-Entry-543");
            store = new PasswordStore(path);
            Check(store.Names.Select(store.Get).OrderBy(p => p).SequenceEqual(expected.OrderBy(p => p)), "编辑后旧密码丢失");
            CheckNoPlaintext(path, expected.ToArray());
        }

        static void TestTamperedStore()
        {
            string path = Path.Combine(Output(), "profiles.dat");
            new PasswordStore(path).Set("原记录", "Keep-012");
            byte[] damaged = File.ReadAllBytes(path);
            damaged[damaged.Length - 1] ^= 1;
            File.WriteAllBytes(path, damaged);
            bool rejected = false;
            try { new PasswordStore(path).Set("新记录", "Replace-012"); }
            catch (CryptographicException) { rejected = true; }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllBytes(path).SequenceEqual(damaged), "损坏库未拒绝或已被覆盖");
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
