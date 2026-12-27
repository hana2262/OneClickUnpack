using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace OneClickUnpack
{
    public partial class PasswordWindow : Window
    {
        private readonly PasswordBox[] fields = new PasswordBox[Extractor.MaxDepth];
        private readonly PasswordStore store;
        private readonly string[] target;
        private readonly int depth;

        internal PasswordWindow(Window owner, string[] target, int depth = 0, string file = null, bool retry = false)
        {
            InitializeComponent();
            Owner = owner;
            MaxHeight = SystemParameters.WorkArea.Height;
            this.target = target;
            this.depth = depth;
            if (depth > 0)
            {
                TitleLine.Text = $"第 {depth} 层" + (!retry ? "需要密码" : string.IsNullOrEmpty(target[depth - 1])
                    ? "需要另一个密码" : "密码不正确或加密数据损坏");
                ArchiveName.Text = file;
                ArchiveName.Visibility = Visibility.Visible;
                Skip.Content = "跳过此包";
            }
            for (int i = 0; i < fields.Length; i++)
            {
                string label = $"第 {i + 1} 层";
                var panel = new DockPanel { Margin = new Thickness(0, 0, 12, 10) };
                panel.Children.Add(new TextBlock { Text = label, Width = 56, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = SystemColor(i + 1 == depth ? "Accent" : "Ink") });
                var box = new PasswordBox { BorderThickness = new Thickness(0), MaxLength = 256,
                    VerticalContentAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(box, label + "密码");
                fields[i] = box;
                panel.Children.Add(new Border { Style = (Style)FindResource("Field"), Child = box });
                Fields.Children.Add(panel);
            }
            Fill(target);
            Loaded += (s, e) =>
            {
                var box = fields[Math.Max(0, depth - 1)];
                box.Focus();
                box.SelectAll();
            };
            try
            {
                store = new PasswordStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OneClickUnpack", "profiles.dat"));
                Refresh();
            }
            catch (Exception)
            {
                Profiles.IsEnabled = SaveButton.IsEnabled = DeleteButton.IsEnabled = false;
                Warn("本机密码库无法读取，已保护原文件。仍可仅本次使用。");
            }
        }

        private System.Windows.Media.Brush SystemColor(string key) => (System.Windows.Media.Brush)FindResource(key);

        private void Refresh()
        {
            Profiles.ItemsSource = store.Names.OrderBy(n => n).ToArray();
            Profiles.Text = "";
        }

        private void Fill(string[] values)
        {
            for (int i = 0; i < fields.Length; i++) fields[i].Password = values[i] ?? "";
        }

        private void Warn(string message)
        {
            Note.Foreground = SystemColor("Warning");
            Note.Text = message;
        }

        private void Choose(object sender, SelectionChangedEventArgs e)
        {
            if (Profiles.SelectedItem is string name) Fill(store.Get(name));
        }

        private void Reset(object sender, RoutedEventArgs e)
        {
            Profiles.SelectedIndex = -1;
            Profiles.Text = "";
            Fill(new string[fields.Length]);
        }

        private void DeleteProfile(object sender, RoutedEventArgs e)
        {
            string name = Profiles.Text.Trim();
            if (store.Get(name) == null) { Warn("请先选择要删除的方案。"); return; }
            if (MessageBox.Show(this, $"删除本机保存的“{name}”？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                store.Set(name, null);
                Refresh();
                Reset(sender, e);
            }
            catch (Exception) { Warn("无法删除，请检查密码库文件权限。"); }
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            string name = Profiles.Text.Trim();
            if (name.Length == 0 || name.Length > 60) { Warn("请输入 1 到 60 个字的方案名。"); return; }
            string[] values = fields.Select(field => field.Password).ToArray();
            if (values.All(string.IsNullOrEmpty)) { Warn("请至少填写一层密码。"); return; }
            if (store.Get(name) != null &&
                MessageBox.Show(this, $"更新本机保存的“{name}”？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { store.Set(name, values); }
            catch (Exception) { Warn("保存失败，可以选择仅本次使用。"); return; }
            Apply(sender, e);
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (depth > 0 && !fields.Take(depth).Any(field => field.Password.Length > 0))
            {
                Warn($"请填写第 {depth} 层的密码，或选择跳过此包。");
                return;
            }
            for (int i = 0; i < fields.Length; i++) target[i] = fields[i].Password;
            DialogResult = true;
        }
    }
}
