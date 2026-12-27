using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OneClickUnpack
{
    public partial class PasswordWindow : Window
    {
        private readonly PasswordStore store;
        private sealed class Row
        {
            public string Name { get; set; }
            public string Rule { get; set; }
        }
        public string Choice { get; private set; }

        internal PasswordWindow(Window owner, PasswordStore store, string preset, string file = null, bool retry = false)
        {
            InitializeComponent();
            Owner = owner;
            MaxHeight = SystemParameters.WorkArea.Height;
            this.store = store;
            if (file != null)
            {
                TitleLine.Text = retry ? "密码不正确或加密数据损坏" : "这个压缩包需要密码";
                ArchiveName.Text = file;
                ArchiveName.Visibility = Visibility.Visible;
                Intro.Text = "选择左侧的常用密码，或直接在右侧输入。无需保存也能继续解压。";
                Skip.Content = "跳过此包";
                ApplyButton.Content = "继续解压";
            }
            Secret.Password = preset;
            if (store == null)
            {
                SaveOptions.IsEnabled = NewButton.IsEnabled = SaveButton.IsEnabled = false;
                Empty.Text = "密码库不可用";
                Message("本机密码库无法读取，已保留原文件。仍可手动输入。", "Warning");
            }
            else Refresh();
            Loaded += (s, e) => Secret.Focus();
        }

        private void Message(string text, string color = "Muted")
        {
            Note.Foreground = (Brush)FindResource(color);
            Note.Text = text;
        }

        private void Refresh(string name = null)
        {
            var items = store.Names.OrderByDescending(n => store.Keyword(n) == "*").ThenBy(n => n)
                .Select(n => new Row { Name = n, Rule = DescribeRule(store.Keyword(n)) }).ToArray();
            SavedCount.Text = $"已保存 · {items.Length}";
            Empty.Visibility = items.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Favorites.ItemsSource = items;
            Favorites.SelectedValue = name;
            if (name != null) Favorites.ScrollIntoView(Favorites.SelectedItem);
        }

        private static string DescribeRule(string keyword)
        {
            if (keyword == "*") return "默认密码";
            return keyword.Length == 0 ? "手动选择" : "文件名包含 " + keyword;
        }

        private void UpdateHint(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Keyword.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DefaultChanged(object sender, RoutedEventArgs e)
        {
            bool active = DefaultChoice.IsChecked == true;
            Keyword.IsEnabled = !active;
            if (active) Keyword.Clear();
            Hint.Text = active ? "默认密码无需关键词" : "留空时，仅供手动选择";
        }

        private void Choose(object sender, SelectionChangedEventArgs e)
        {
            if (!(Favorites.SelectedItem is Row row)) return;
            string name = row.Name;
            EntryName.Text = name;
            EntryName.IsReadOnly = true;
            Secret.Password = store.Get(name);
            string keyword = store.Keyword(name);
            DefaultChoice.IsChecked = keyword == "*";
            Keyword.Text = keyword == "*" ? "" : keyword;
            DeleteButton.Visibility = Visibility.Visible;
            Message("可直接使用此密码。修改密码或匹配规则后，点击保存更新此项。");
        }

        private void UseSelected(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(Favorites, e.OriginalSource as DependencyObject) is ListBoxItem)
                Apply(sender, e);
        }

        private void NewEntry(object sender, RoutedEventArgs e)
        {
            Favorites.SelectedIndex = -1;
            EntryName.IsReadOnly = false;
            EntryName.Clear();
            DefaultChoice.IsChecked = false;
            Keyword.Clear();
            Secret.Clear();
            DeleteButton.Visibility = Visibility.Collapsed;
            Message("填写密码和名称即可保存。关键词留空时，可在需要密码时手动选择。");
            Secret.Focus();
        }

        private void DeleteEntry(object sender, RoutedEventArgs e)
        {
            if (!(Favorites.SelectedItem is Row row)) return;
            string name = row.Name;
            if (MessageBox.Show(this, $"删除本机保存的“{name}”？", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                store.Set(name, null);
                Refresh();
                NewEntry(sender, e);
                Message("已删除此项。", "Accent");
            }
            catch (Exception) { Message("删除失败，请检查密码库文件权限。", "Warning"); }
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            string name = EntryName.Text.Trim();
            if (name.Length == 0) { Message("请为密码取一个名称。", "Warning"); EntryName.Focus(); return; }
            if (Favorites.SelectedItem == null && store.Get(name) != null)
            {
                Message("名称已存在，请在左侧选择该项进行修改，或换一个名称。", "Warning");
                return;
            }
            if (Keyword.Text.Trim() == "*") { Message("如需默认密码，请勾选下方选项。", "Warning"); return; }
            try
            {
                store.Set(name, Secret.Password, DefaultChoice.IsChecked == true ? "*" : Keyword.Text);
                Refresh(name);
                Message("已加密保存。可继续新增，或选择本次要用的密码。", "Accent");
            }
            catch (ArgumentException ex) { Message(ex.Message, "Warning"); }
            catch (Exception) { Message("保存失败，请检查密码库文件权限。仍可使用本次输入。", "Warning"); }
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (Secret.Password.Length == 0)
            {
                Message("请填写密码或选择已保存的密码。", "Warning");
                Secret.Focus();
                return;
            }
            Choice = Secret.Password;
            DialogResult = true;
        }
    }
}
