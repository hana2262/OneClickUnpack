using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace OneClickUnpack
{
    public partial class MainWindow : Window
    {
        private string[] inputs = new string[0];
        private readonly string libraryPath;
        private readonly List<string> history = new List<string>();
        private string destination, resultPath;
        private CancellationTokenSource cancel;
        private bool closing;
        private readonly EngineFiles files = new EngineFiles();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private TransferMeter meter;

        public MainWindow(string[] args) : this(args, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OneClickUnpack", "profiles.dat")) { }

        internal MainWindow(string[] args, string libraryPath)
        {
            this.libraryPath = libraryPath;
            InitializeComponent();
            Closed += (sender, e) => files.Dispose();
            refresh.Tick += (sender, e) => TransferInfo.Text = meter.Describe(clock.Elapsed.TotalSeconds);
            MaxHeight = SystemParameters.WorkArea.Height;
            var icon = new IconBitmapDecoder(new Uri("pack://application:,,,/OneClickUnpack;component/App.ico"),
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BoxArt.Source = icon.Frames.OrderByDescending(f => f.PixelWidth).First();
            if (args.Length > 0) SelectInputs(args);
        }

        private void SelectInputs(string[] paths)
        {
            inputs = paths;
            bool any = paths.Length > 0;
            Selection.Text = any ? Path.GetFileName(paths[0].TrimEnd('\\')) : "把压缩包或文件夹拖到这里";
            if (any && Selection.Text.Length == 0) Selection.Text = paths[0];
            if (paths.Length > 1) Selection.Text += $" 等 {paths.Length} 项";
            Selection.ToolTip = any ? string.Join("\n", paths.Take(12)) : null;
            Hint.Text = !any ? "分卷放在同一目录，拖入任意一卷即可" :
                Directory.Exists(paths[0]) ? "将查找所选目录第一层的压缩包" : "自动匹配同目录分卷，同组只解压一次";
            Start.IsEnabled = any;
            Start.Content = "一键解压";
            ClearSelection.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            OpenFolder.Visibility = Details.Visibility = Visibility.Collapsed;
            SetStatus(any ? "准备就绪" : "支持 ZIP、RAR 和 7Z");
        }

        private void ClearFiles(object sender, RoutedEventArgs e)
        {
            SelectInputs(new string[0]);
            Secret.Clear();
        }

        private void PickFiles(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Multiselect = true, Title = "选择压缩包或任意分卷",
                Filter = "所有文件（可选任意分卷）|*.*|常用压缩包|*.7z;*.rar;*.zip;*.001;*.z01;*.r00" };
            if (dialog.ShowDialog(this) == true) SelectInputs(dialog.FileNames);
        }

        private string Folder(string description)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = description })
            {
                return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
            }
        }

        private void PickFolder(object sender, RoutedEventArgs e)
        {
            string path = Folder("选择存放压缩包的文件夹（只扫描第一层）");
            if (path != null) SelectInputs(new[] { path });
        }

        private void ChooseDestination(object sender, RoutedEventArgs e)
        {
            string path = Folder("选择保存位置，每组压缩包会新建独立目录");
            if (path == null) return;
            Destination.Text = destination = path;
            Destination.ToolTip = path;
            ResetFolder.Visibility = Visibility.Visible;
        }

        private void RestoreDefault(object sender, RoutedEventArgs e)
        {
            destination = null;
            Destination.Text = "在压缩包旁新建同名文件夹";
            Destination.ToolTip = null;
            ResetFolder.Visibility = Visibility.Collapsed;
        }

        private void EditPasswords(object sender, RoutedEventArgs e)
        {
            var dialog = new PasswordWindow(this, OpenLibrary(), Secret.Password);
            if (dialog.ShowDialog() == true) Secret.Password = dialog.Choice;
        }

        private void PasswordChanged(object sender, RoutedEventArgs e)
        {
            Placeholder.Visibility = Secret.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private PasswordStore OpenLibrary()
        {
            try { return new PasswordStore(libraryPath); }
            catch (Exception) { return null; }
        }

        private void DragFiles(object sender, DragEventArgs e)
        {
            bool valid = cancel == null && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
            if (valid) DropArea.Fill = (Brush)FindResource("Selected");
            e.Handled = true;
        }

        private void LeaveFiles(object sender, DragEventArgs e) => DropArea.Fill = (Brush)FindResource("Panel");

        private void DropFiles(object sender, DragEventArgs e)
        {
            LeaveFiles(sender, e);
            if (cancel == null && e.Data.GetData(DataFormats.FileDrop) is string[] paths) SelectInputs(paths);
            e.Handled = true;
        }

        private void SetStatus(string text, string color = "Muted")
        {
            Status.Text = text;
            Status.ToolTip = text;
            Status.Foreground = (Brush)FindResource(color);
        }

        private void Log(string text)
        {
            history.Add(text);
            if (!cancel.IsCancellationRequested) SetStatus(text);
        }

        private void ResetTransfer(string message)
        {
            refresh.Stop();
            meter = null;
            TransferInfo.Text = message;
            Percent.Text = "";
            Progress.IsIndeterminate = true;
            Progress.Value = 0;
        }

        private void ReportProgress(int value)
        {
            if (cancel.IsCancellationRequested) return;
            if (value < 0) { ResetTransfer("正在检查压缩包…"); return; }
            if (value >= 100) { ResetTransfer("本阶段正在收尾…"); return; }
            Progress.IsIndeterminate = false;
            Progress.Value = value;
            Percent.Text = value + "%";
            if (meter == null) TransferInfo.Text = TransferMeter.Sampling;
        }

        private void ReportTransfer(long done, long total)
        {
            if (cancel.IsCancellationRequested) return;
            if (done >= total && total > 0) { ReportProgress(100); return; }
            if (meter == null)
            {
                meter = new TransferMeter();
                TransferInfo.Text = TransferMeter.Sampling;
                refresh.Start();
            }
            meter.Report(done, total, clock.Elapsed.TotalSeconds);
            if (total > 0) ReportProgress(Math.Min(99, (int)(100.0 * done / total)));
        }

        private void StopTask()
        {
            cancel.Cancel();
            Start.IsEnabled = false;
            ResetTransfer("");
            SetStatus("正在取消并清理临时文件…");
        }

        private async void StartOrCancel(object sender, RoutedEventArgs e)
        {
            if (cancel != null) { StopTask(); return; }
            cancel = new CancellationTokenSource();
            var token = cancel.Token;
            var recursive = Nested.IsChecked == true;
            bool fast = recursive && FastMode.IsChecked == true;
            string password = Secret.Password;
            var store = OpenLibrary();
            Options.IsEnabled = false;
            OpenFolder.Visibility = About.Visibility = Details.Visibility = Visibility.Collapsed;
            Start.Content = "取消解压";
            Start.IsDefault = false;
            Progress.Visibility = TransferInfo.Visibility = Visibility.Visible;
            ResetTransfer("正在查找压缩包…");
            resultPath = null;
            history.Clear();
            if (store == null) history.Add("无法读取常用密码库，已保留原文件，本次可手动输入。");
            SetStatus("正在准备…");
            Extractor job = null;
            try
            {
                var result = await Task.Run(() =>
                {
                    job = new Extractor(files.Unpack(), line => Dispatcher.Invoke(() => Log(line)),
                        value => Dispatcher.Invoke(() => ReportProgress(value)), token)
                    {
                        Recursive = recursive, FastMode = fast, Store = store,
                        Transfer = (done, total) => Dispatcher.Invoke(() => ReportTransfer(done, total))
                    };
                    job.AskPassword = (name, depth, retry) => Dispatcher.Invoke(() =>
                    {
                        token.ThrowIfCancellationRequested();
                        ResetTransfer("等待输入解压密码…");
                        var prompt = new PasswordWindow(this, store, "", name, retry);
                        bool accepted = prompt.ShowDialog() == true;
                        ResetTransfer("正在检查压缩包…");
                        return accepted ? prompt.Choice : null;
                    });
                    return job.Run(inputs, destination, password);
                });
                string summary = $"解压完成 · 共 {result.Completed} 个压缩包";
                if (result.SkippedBytes > 0)
                {
                    long bytes = result.SkippedBytes;
                    string saved = bytes >= 1e9 ? $"{bytes / 1e9:F2} GB" : bytes >= 1e6 ? $"{bytes / 1e6:F1} MB" :
                                   bytes >= 1000 ? $"{bytes / 1e3:F1} KB" : $"{bytes} B";
                    summary = $"完成 {result.Completed} 个包 · 少写 {saved}";
                    history.Add($"减少中间文件写入 · {saved}（{bytes:N0} 字节）");
                }
                if (result.Errors.Count == 0) SetStatus(summary, "Accent");
                else if (result.Completed == 0) SetStatus(result.Errors[0], "Warning");
                else SetStatus($"已解压 {result.Completed} 个，{result.Errors.Count} 项未完成", "Warning");
            }
            catch (OperationCanceledException) { SetStatus("已取消，已完成的结果保留"); }
            catch (Exception ex)
            {
                history.Add(ex.Message);
                SetStatus("解压中断，请查看记录", "Warning");
            }
            finally
            {
                var outputs = job?.Result?.Outputs;
                if (outputs != null && outputs.Count > 0)
                {
                    bool single = job.Result.Errors.Count == 0 && job.Result.FinalFolders.Count == 1 && !token.IsCancellationRequested;
                    resultPath = single ? job.Result.FinalFolders[0] :
                        outputs.Count == 1 ? outputs[0] : Path.GetDirectoryName(outputs[0]);
                    OpenFolder.Content = single && job.Result.Completed > 1 ? "打开最内层" : "打开结果";
                    OpenFolder.Visibility = Visibility.Visible;
                    OpenFolder.ToolTip = resultPath;
                }
                Secret.Clear();
                password = null;
                store = null;
                Options.IsEnabled = true;
                ResetTransfer("");
                Progress.Visibility = TransferInfo.Visibility = Visibility.Collapsed;
                About.Visibility = Visibility.Visible;
                Details.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                Start.Content = "再次解压";
                Start.IsEnabled = true;
                Start.IsDefault = true;
                cancel.Dispose();
                cancel = null;
                if (closing) Close();
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (cancel == null) return;
            e.Cancel = true;
            closing = true;
            StopTask();
        }

        private void OpenResult(object sender, RoutedEventArgs e)
        {
            if (!Directory.Exists(resultPath)) { SetStatus("结果文件夹不存在", "Warning"); return; }
            try { Process.Start(new ProcessStartInfo(resultPath) { UseShellExecute = true, Verb = "open" }); }
            catch (Win32Exception) { SetStatus("无法打开目录，请在记录中查看路径", "Warning"); }
        }

        private void ViewLog(object sender, RoutedEventArgs e) => ShowText("本次解压记录", string.Join("\r\n\r\n", history));
        private void ViewAbout(object sender, RoutedEventArgs e) => ShowText("关于与许可", Program.License());

        private void ShowText(string title, string text)
        {
            new Window
            {
                Owner = this, Title = title, Width = 610, Height = 438, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBox
                {
                    IsReadOnly = true, Padding = new Thickness(18), BorderThickness = new Thickness(0),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap,
                    Text = text, FontFamily = FontFamily, FontSize = 14
                }
            }.ShowDialog();
        }
    }
}
