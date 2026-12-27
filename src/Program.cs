using System;
using System.IO;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("一键解压器")]
[assembly: AssemblyProduct("OneClickUnpack")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace OneClickUnpack
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] files)
        {
            var app = new Application();
            app.Resources.Source = new Uri("Theme.xaml", UriKind.Relative);
            app.Run(new MainWindow(files));
        }

        public static string License()
        {
            string text = "OneClickUnpack 1.1.0  ·  Windows x64\r\n\r\n" +
                "本程序内置原版 7-Zip 26.06 的 7z.exe 与 7z.dll，遵循 GNU LGPL 及下列许可条款。\r\n" +
                "主页  https://www.7-zip.org/\r\n" +
                "对应源码  https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z\r\n\r\n";
            foreach (string name in new[] { "License.txt", "copying.txt" })
                using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
                    text += reader.ReadToEnd() + "\r\n";
            return text;
        }
    }

    internal sealed class EngineFiles : IDisposable
    {
        private readonly string dir = Path.Combine(Path.GetTempPath(), "OneClickUnpack-" + Guid.NewGuid().ToString("N"));
        public string Unpack()
        {
            Directory.CreateDirectory(dir);
            foreach (string name in new[] { "7z.exe", "7z.dll" })
            {
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using (var file = File.Open(Path.Combine(dir, name), FileMode.CreateNew))
                    source.CopyTo(file);
            }
            return Path.Combine(dir, "7z.exe");
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
